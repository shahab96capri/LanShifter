using System;

namespace LanShifter.Update
{
    /// <summary>Why an update step failed, so the app can say it plainly (and in Persian).</summary>
    public enum UpdateErrorKind
    {
        Network,
        RateLimited,
        NoRelease,
        BadResponse,
        NoPackage,
        NoChecksum,
        ChecksumMismatch,
        UntrustedSource,
        Interrupted,
        InvalidPackage,
        Signature,
        AccessDenied,
        InstallFailed,
        Cancelled,
    }

    public sealed class UpdateException : Exception
    {
        public UpdateException(UpdateErrorKind kind, string message, Exception inner = null) : base(message, inner) => Kind = kind;

        public UpdateErrorKind Kind { get; }
    }
}
