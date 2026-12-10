using System.Security.Cryptography;

namespace Ewan.Application.Identity;

/// <summary>
/// Q-05 (escalation E5): how verification and reset codes are made and shown. Laravel stored a fixed <c>1111</c> unless SMS
/// was on and returned every code in the answer (<c>dev_message</c>, <c>data.code</c>).
/// </summary>
public sealed class OtpOptions
{
    public const string Section = "Otp";

    /// <summary>Codes appear in <c>dev_message</c> / <c>data.code</c> (the keys stay, null otherwise). Default: everywhere but Production.</summary>
    public bool ExposeCodes { get; init; }

    /// <summary>A development convenience: every code is this one. Ignored in Production.</summary>
    public long? FixedCode { get; init; }
}

/// <summary>The one place codes are made: the code stored is the code sent (Q-05, E5).</summary>
public sealed class OtpCodes(OtpOptions options)
{
    /// <summary>A new 4-digit code (Laravel's <c>mt_rand(1111, 9999)</c> range), or the configured development code.</summary>
    public long Next() => options.FixedCode ?? RandomNumberGenerator.GetInt32(1111, 10000);

    /// <summary>What an answer prints for <paramref name="code"/>: the code when exposure is on, otherwise null.</summary>
    public object? Shown(object? code) => options.ExposeCodes ? code : null;
}
