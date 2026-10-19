using System.Diagnostics;

namespace SdsStudio.Services.Documents;

/// <summary>Result of an HTML → PDF conversion. <see cref="Error"/> is set when no PDF was written.</summary>
public sealed record PdfResult(string? PdfPath, string? Error)
{
    public bool Ok => PdfPath is not null;
}

/// <summary>
/// Turns a printable HTML page (the ICS 214) into a PDF with LibreOffice, the same tool the house
/// doc pipeline uses (docs/docs_generators/make_pdf.py). That script drives LibreOffice over UNO only
/// so it can fill in a Word table of contents; an HTML page has none, so the plain headless
/// conversion is enough here and no Python/UNO is needed. LibreOffice is optional: when it is not
/// installed, <see cref="IsAvailable"/> is false and callers offer the printable HTML page instead
/// (any browser's Print → Save as PDF gives the same result by hand).
///
/// The conversion uses its own throw-away LibreOffice profile, so it neither disturbs nor is blocked
/// by a LibreOffice window the user already has open.
/// </summary>
public static class LibreOfficePdf
{
    /// <summary>
    /// Open the page as an ordinary Writer document ("HTML (StarWriter)") rather than as Writer/Web.
    /// Measured 2026-10-18 on LibreOffice's headless converter: the Writer/Web route pads every table
    /// row to about two lines, so the 24-row first page spilled onto a second sheet; the Writer route
    /// keeps rows at one line and the PDF has the same pages as the printed HTML.
    /// </summary>
    public const string HtmlImportFilter = "HTML (StarWriter)";

    /// <summary>Writer's PDF export filter (pairs with <see cref="HtmlImportFilter"/>).</summary>
    public const string PdfExportFilter = "pdf:writer_pdf_Export";

    /// <summary>A first conversion has to create a LibreOffice profile, which can take a while on a Pi.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(2);

    // Same install locations make_pdf.py checks.
    private static readonly string[] Candidates =
    {
        @"C:\Program Files\LibreOffice\program\soffice.exe",
        @"C:\Program Files (x86)\LibreOffice\program\soffice.exe",
        "/Applications/LibreOffice.app/Contents/MacOS/soffice",
    };

    /// <summary>The LibreOffice program (soffice/libreoffice on PATH, or its usual install folder), or null.</summary>
    public static string? FindSoffice()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        var exts = OperatingSystem.IsWindows() ? new[] { ".exe", ".com", "" } : new[] { "" };
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            foreach (var name in new[] { "soffice", "libreoffice" })
                foreach (var ext in exts)
                {
                    var candidate = Path.Combine(dir.Trim('"'), name + ext);
                    if (File.Exists(candidate)) return candidate;
                }
        return Candidates.FirstOrDefault(File.Exists);
    }

    public static bool IsAvailable => FindSoffice() is not null;

    /// <summary>
    /// Converts <paramref name="htmlPath"/> to <paramref name="pdfPath"/>. Never throws for a missing
    /// LibreOffice or a failed conversion — the reason is in <see cref="PdfResult.Error"/>.
    /// </summary>
    public static async Task<PdfResult> ConvertHtmlAsync(string htmlPath, string pdfPath, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (FindSoffice() is not { } soffice)
            return new(null, "LibreOffice is not installed, so no PDF was made. Open the printable page in a web browser and use Print → Save as PDF.");
        var work = Path.Combine(Path.GetTempPath(), "SdsStudio-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var psi = new ProcessStartInfo(soffice)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-env:UserInstallation=" + new Uri(Path.Combine(work, "profile")).AbsoluteUri);
            psi.ArgumentList.Add("--headless");
            psi.ArgumentList.Add("--norestore");
            psi.ArgumentList.Add("--infilter=" + HtmlImportFilter);
            psi.ArgumentList.Add("--convert-to");
            psi.ArgumentList.Add(PdfExportFilter);
            psi.ArgumentList.Add("--outdir");
            psi.ArgumentList.Add(work);
            psi.ArgumentList.Add(Path.GetFullPath(htmlPath));

            using var process = Process.Start(psi);
            if (process is null) return new(null, $"Couldn't start LibreOffice ({soffice}).");
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout ?? DefaultTimeout);
            try { await process.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                if (ct.IsCancellationRequested) throw;
                return new(null, "LibreOffice took too long to make the PDF and was stopped.");
            }
            var made = Path.Combine(work, Path.GetFileNameWithoutExtension(htmlPath) + ".pdf");
            if (process.ExitCode != 0 || !File.Exists(made))
            {
                var detail = ((await stderr.ConfigureAwait(false)) + " " + (await stdout.ConfigureAwait(false))).Trim();
                return new(null, $"LibreOffice couldn't make the PDF (exit code {process.ExitCode}){(detail.Length > 0 ? ": " + detail : ".")}");
            }
            File.Copy(made, pdfPath, overwrite: true);
            return new(pdfPath, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return new(null, $"Couldn't make the PDF: {ex.Message}");
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine($"LibreOfficePdf: couldn't remove {work}: {ex.Message}");
            }
        }
    }

    /// <summary>Writes <paramref name="html"/> beside nothing (a temp file) and converts it to <paramref name="pdfPath"/>.</summary>
    public static async Task<PdfResult> ConvertHtmlTextAsync(string html, string pdfPath, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var dir = Path.Combine(Path.GetTempPath(), "SdsStudio-html-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var htmlPath = Path.Combine(dir, Path.GetFileNameWithoutExtension(pdfPath) + ".html");
        try
        {
            await File.WriteAllTextAsync(htmlPath, html, new System.Text.UTF8Encoding(false), ct).ConfigureAwait(false);
            return await ConvertHtmlAsync(htmlPath, pdfPath, timeout, ct).ConfigureAwait(false);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine($"LibreOfficePdf: couldn't remove {dir}: {ex.Message}");
            }
        }
    }
}
