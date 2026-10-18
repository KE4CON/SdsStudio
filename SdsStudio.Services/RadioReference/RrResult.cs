namespace SdsStudio.Services.RadioReference;

/// <summary>Why a RadioReference call failed.</summary>
public enum RrErrorKind
{
    None,
    /// <summary>Missing username/password/app key or a bad argument; nothing was sent.</summary>
    InvalidInput,
    /// <summary>RadioReference rejected the login (SOAP faultcode "AUTH").</summary>
    Authentication,
    /// <summary>Any other SOAP fault returned by RadioReference.</summary>
    Fault,
    /// <summary>HTTP error with no SOAP fault (e.g. HTTP 500 with an empty body).</summary>
    Http,
    /// <summary>Could not reach the server (DNS, TLS, connection reset, ...).</summary>
    Network,
    /// <summary>The request timed out.</summary>
    Timeout,
    /// <summary>The caller cancelled.</summary>
    Cancelled,
    /// <summary>The reply was not the XML shape the WSDL describes.</summary>
    Parse,
}

/// <summary>
/// Result of a RadioReference call. Public RadioReference APIs never throw: they return a failed
/// result with a plain-language <see cref="Message"/>. Messages never contain credentials.
/// </summary>
public sealed record RrResult<T>
{
    private RrResult(bool success, T? value, RrErrorKind error, string message)
    {
        Success = success; Value = value; Error = error; Message = message;
    }

    public bool Success { get; }
    public T? Value { get; }
    public RrErrorKind Error { get; }
    public string Message { get; }

    public static RrResult<T> Ok(T value) => new(true, value, RrErrorKind.None, "");
    public static RrResult<T> Fail(RrErrorKind error, string message) => new(false, default, error, message);

    /// <summary>Carries a failure over to a result of another type.</summary>
    public RrResult<TOther> As<TOther>() => RrResult<TOther>.Fail(Error, Message);

    public override string ToString() => Success ? $"OK: {Value}" : $"{Error}: {Message}";
}

/// <summary>
/// The user's own RadioReference login and the application key. Kept only in memory for the
/// calls that need it: this type is deliberately not a record (so the compiler doesn't generate a
/// ToString/Equals that prints the password) and nothing in SdsStudio.Services logs or saves it.
/// Requires an active RadioReference Premium Subscription on the user's account
/// (support.radioreference.com, "Database Web Service API").
/// </summary>
public sealed class RadioReferenceCredentials
{
    public RadioReferenceCredentials(string username, string password, string appKey)
    {
        Username = username ?? "";
        Password = password ?? "";
        AppKey = appKey ?? "";
    }

    /// <summary>RadioReference USERNAME (not the e-mail address — RR rejects e-mail logins).</summary>
    public string Username { get; }
    public string Password { get; }
    /// <summary>Application key issued by RadioReference for this program (radioreference.com/account/api).</summary>
    public string AppKey { get; }

    public bool IsComplete => Username.Trim().Length > 0 && Password.Length > 0 && AppKey.Trim().Length > 0;

    /// <summary>Redacted: never shows the password or app key.</summary>
    public override string ToString() => $"RadioReference user '{Username}' (password and app key hidden)";
}
