using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;

namespace SdsStudio.Services.RadioReference;

/// <summary>
/// Fetches everything one import needs from RadioReference, THEN changes the list — so a failed
/// or cancelled download leaves the favorites list untouched. Never throws: failures come back as
/// an <see cref="RrResult{T}"/> with a message.
/// The list is modified on the caller's thread after the awaits; a UI caller should invoke this
/// from (or marshal the result to) the UI thread.
/// </summary>
public sealed class RadioReferenceImporter
{
    private readonly RadioReferenceClient _client;

    public RadioReferenceImporter(RadioReferenceClient client) => _client = client ?? throw new ArgumentNullException(nameof(client));

    /// <summary>Downloads a trunked system (details, sites, talkgroup categories, talkgroups) and adds it to <paramref name="list"/>.</summary>
    public async Task<RrResult<ImportReport>> ImportTrunkedSystemAsync(FavoritesList list, int systemId, RrImportOptions? options = null,
        CancellationToken ct = default)
    {
        var details = await _client.GetTrunkedSystemAsync(systemId, ct).ConfigureAwait(false);
        if (!details.Success) return details.As<ImportReport>();
        var mapping = RrSystemTypes.Map(details.Value!.Type, details.Value.Flavor);

        var sites = await _client.GetSitesAsync(systemId, ct).ConfigureAwait(false);
        if (!sites.Success) return sites.As<ImportReport>();

        IReadOnlyList<RrTalkgroupCategory> cats = Array.Empty<RrTalkgroupCategory>();
        IReadOnlyList<RrTalkgroup> tgs = Array.Empty<RrTalkgroup>();
        if (mapping.Kind == RrSystemKind.Trunked)
        {
            var c = await _client.GetTalkgroupCategoriesAsync(systemId, ct).ConfigureAwait(false);
            if (!c.Success) return c.As<ImportReport>();
            var t = await _client.GetTalkgroupsAsync(systemId, ct: ct).ConfigureAwait(false);
            if (!t.Success) return t.As<ImportReport>();
            cats = c.Value!;
            tgs = t.Value!;
        }
        return RrResult<ImportReport>.Ok(RadioReferenceMapper.AddTrunkedSystem(list, details.Value, sites.Value!, cats, tgs, options));
    }

    /// <summary>
    /// Downloads the frequencies of the chosen subcategories (from <see cref="RadioReferenceClient.GetCountyInfoAsync"/>)
    /// and adds them to conventional system <paramref name="systemName"/>, one department per subcategory.
    /// </summary>
    public async Task<RrResult<ImportReport>> ImportSubcategoriesAsync(FavoritesList list, string systemName,
        IReadOnlyList<RrSubcategory> subcategories, RrImportOptions? options = null, CancellationToken ct = default)
    {
        var modes = await _client.GetModesAsync(ct).ConfigureAwait(false);
        if (!modes.Success) return modes.As<ImportReport>();
        var modeNames = modes.Value!.GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First().Name);

        var fetched = new List<RrSubcategoryFrequencies>();
        foreach (var sub in subcategories)
        {
            var freqs = await _client.GetSubcategoryFrequenciesAsync(sub.Id, ct).ConfigureAwait(false);
            if (!freqs.Success) return freqs.As<ImportReport>();
            fetched.Add(new RrSubcategoryFrequencies(sub, freqs.Value!));
        }
        return RrResult<ImportReport>.Ok(RadioReferenceMapper.AddConventional(list, systemName, fetched, modeNames, options));
    }
}
