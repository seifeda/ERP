using ERP.SharedKernel.Results;

namespace ERP.SharedKernel.Security;

public static class MakerCheckerPolicy
{
    public static Result EnsureDualControl(
        bool makerCheckerEnabled,
        string? makerUserId,
        string? checkerUserId,
        string operationName)
    {
        if (!makerCheckerEnabled)
        {
            return Result.Success();
        }

        if (!string.IsNullOrWhiteSpace(makerUserId)
            && !string.IsNullOrWhiteSpace(checkerUserId)
            && string.Equals(makerUserId.Trim(), checkerUserId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Error.Forbidden(
                "security.maker_checker_violation",
                $"Maker-checker policy prevents '{checkerUserId}' from {operationName} their own record. A different authorized user must check and approve it.");
        }

        return Result.Success();
    }
}
