namespace Ewan.Application.Writes;

/// <summary>
/// Design S-014: write paths shared by several route stories and switch units, with Laravel-identical SQL semantics
/// (the cross-unit writers of §6.2). Route stories call these instead of re-implementing them.
/// </summary>
public interface ILaravelWrites
{
    Task MergeGuestCartAsync(string guestToken, ulong userId, CancellationToken cancellationToken);

    Task MergeGuestFavouritesAsync(string guestToken, ulong userId, CancellationToken cancellationToken);

    Task CascadePhoneCodeAsync(string oldCode, string newCode, CancellationToken cancellationToken);

    Task IncrementProductDetailStockAsync(ulong productId, ulong productDetailId, long amount, CancellationToken cancellationToken);

    Task AssignCheckoutStockAsync(ulong providerProductDetailId, ulong productId, long quantity, CancellationToken cancellationToken);

    Task IncrementCouponUsageAsync(string code, CancellationToken cancellationToken);

    Task<ulong> ChargeWalletAsync(ulong userId, string amount, string? transactionId, CancellationToken cancellationToken);
}
