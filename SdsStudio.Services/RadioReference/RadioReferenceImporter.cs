using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;

namespace SdsStudio.Services.RadioReference;

/// <summary>
/// Everything one import downloaded, not yet applied to a list. <see cref="ApplyTo"/> is synchronous
/// and does no I/O, so a UI caller can download off the UI thread and apply on it.
/// </summary>
public sealed class RrPreparedImport
{
    private readonly Func<FavoritesList, ImportReport> _apply;
    internal RrPreparedImport(Func<FavoritesList, ImportReport> apply) => _apply = apply;

    /// <summary>Adds the downloaded system(s) to <paramref name="list"/>. Call on the thread that owns the list.</summary>
    public ImportReport ApplyTo(FavoritesList list) => _apply(list ?? throw new ArgumentNullException(nameof(list)));
}

/// <summary>
/// Fetches everything one import needs from RadioReference, THEN changes the list — so a failed
/// or cancelled download leaves the favorites list untouched. Never throws: failures come back as
/// an <see cref="RrResult{T}"/> with a message.
/// <para>
/// Threading: the downloads use ConfigureAwait(false), so the <c>Import*Async</c> methods change the
/// list on a thread-pool thread. A UI caller whose list is bound to the screen must instead call
/// <c>Fetch*Async</c> and apply the result with <see cref="RrPreparedImport.ApplyTo"/> on the UI thread.
/// </para>
/// </summary>
public sealed class RadioReferenceImporter
{
    private readonly RadioReferenceClient _client;

    public RadioReferenceImporter(RadioReferenceClient client) => _client = client ?? throw new ArgumentNullException(nameof(client));

    /// <summary>Downloads a trunked system and adds it to <paramref name="list"/> (on a thread-pool thread — see the class notes).</summary>
    public async Task<RrResult<ImportReport>> ImportTrunkedSystemAsync(FavoritesList list, int systemId, RrImportOptions? options = null,
        CancellationToken ct = default) =>
        Apply(await FetchTrunkedSystemAsync(systemId, options, ct).ConfigureAwait(false), list);

    /// <summary>Downloads subcategories and adds them to <paramref name="list"/> (on a thread-pool thread — see the class notes).</summary>
    public async Task<RrResult<ImportReport>> ImportSubcategoriesAsync(FavoritesList list, string systemName,
        IReadOnlyList<RrSubcategory> subcategories, RrImportOptions? options = null, CancellationToken ct = default) =>
        Apply(await FetchSubcategoriesAsync(systemName, subcategories, options, ct).ConfigureAwait(false), list);

    private static RrResult<ImportReport> Apply(RrResult<RrPreparedImport> prepared, FavoritesList list) =>
        prepared.Success ? RrResult<ImportReport>.Ok(prepared.Value!.ApplyTo(list)) : prepared.As<ImportReport>();

    /// <summary>Downloads a trunked system (details, sites, talkgroup categories, talkgroups). Touches no list.</summary>
    public async Task<RrResult<RrPreparedImport>> FetchTrunkedSystemAsync(int systemId, RrImportOptions? options = null,
        CancellationToken ct = default)
    {
        var details = await _client.GetTrunkedSystemAsync(systemId, ct).ConfigureAwait(false);
        if (!details.Success) return details.As<RrPreparedImport>();
        var mapping = RrSystemTypes.Map(details.Value!.Type, details.Value.Flavor);

        var sites = await _client.GetSitesAsync(systemId, ct).ConfigureAwait(false);
        if (!sites.Success) return sites.As<RrPreparedImport>();

        IReadOnlyList<RrTalkgroupCategory> cats = Array.Empty<RrTalkgroupCategory>();
        IReadOnlyList<RrTalkgroup> tgs = Array.Empty<RrTalkgroup>();
        if (mapping.Kind == RrSystemKind.Trunked)
        {
            var c = await _client.GetTalkgroupCategoriesAsync(systemId, ct).ConfigureAwait(false);
            if (!c.Success) return c.As<RrPreparedImport>();
            var t = await _client.GetTalkgroupsAsync(systemId, ct: ct).ConfigureAwait(false);
            if (!t.Success) return t.As<RrPreparedImport>();
            cats = c.Value!;
            tgs = t.Value!;
        }
        var system = details.Value;
        var siteList = sites.Value!;
        return RrResult<RrPreparedImport>.Ok(new RrPreparedImport(
            list => RadioReferenceMapper.AddTrunkedSystem(list, system, siteList, cats, tgs, options)));
    }

    /// <summary>
    /// Downloads the frequencies of the chosen subcategories (from <see cref="RadioReferenceClient.GetCountyInfoAsync"/>)
    /// for conventional system <paramref name="systemName"/>, one department per subcategory. Touches no list.
    /// </summary>
    public async Task<RrResult<RrPreparedImport>> FetchSubcategoriesAsync(string systemName,
        IReadOnlyList<RrSubcategory> subcategories, RrImportOptions? options = null, CancellationToken ct = default)
    {
        var modes = await _client.GetModesAsync(ct).ConfigureAwait(false);
        if (!modes.Success) return modes.As<RrPreparedImport>();
        var modeNames = modes.Value!.GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First().Name);

        var fetched = new List<RrSubcategoryFrequencies>();
        foreach (var sub in subcategories)
        {
            var freqs = await _client.GetSubcategoryFrequenciesAsync(sub.Id, ct).ConfigureAwait(false);
            if (!freqs.Success) return freqs.As<RrPreparedImport>();
            fetched.Add(new RrSubcategoryFrequencies(sub, freqs.Value!));
        }
        return RrResult<RrPreparedImport>.Ok(new RrPreparedImport(
            list => RadioReferenceMapper.AddConventional(list, systemName, fetched, modeNames, options)));
    }
}
