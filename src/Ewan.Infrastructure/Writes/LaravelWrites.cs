using System.Data.Common;
using System.Globalization;
using Dapper;
using Ewan.Application.Errors;
using Ewan.Application.Persistence;
using Ewan.Application.Writes;

namespace Ewan.Infrastructure.Writes;

/// <summary>
/// Design S-014: the shared write paths of origin/release with the statements, order and effects Laravel's Eloquent
/// issues (recorded by tools/Ewan.GoldenRecorder --primitives-protocol; Eloquent's information_schema look-ups for
/// mass-assignment guarding are metadata reads and not reproduced). Timestamps are Asia/Riyadh wall time.
/// </summary>
public sealed class LaravelWrites(IEwanConnectionFactory connections, TimeProvider clock) : ILaravelWrites
{
    private static readonly TimeZoneInfo Riyadh = TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh");

    /// <summary>Test hook: every statement text, in execution order.</summary>
    internal Action<string>? OnSql { get; set; }

    /// <summary><c>Traits\Cart::addGuestDataToUserCart</c> (called on login/verify with a guest_token).</summary>
    public async Task MergeGuestCartAsync(string guestToken, ulong userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(guestToken);
        await using var db = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        var guestCart = await FirstAsync<CartRow>(db, "select * from `carts` where (`guest_token` = @Token and `user_id` is null) limit 1", new { Token = guestToken }, cancellationToken).ConfigureAwait(false);
        var userCart = await FirstAsync<CartRow>(db, "select * from `carts` where (`user_id` = @User and `guest_token` is null) limit 1", new { User = userId }, cancellationToken).ConfigureAwait(false);
        if (userCart is null && guestCart is not null)
        {
            var now = Now();
            var id = await InsertAsync(db, "insert into `carts` (`user_id`, `provider_id`, `guest_token`, `updated_at`, `created_at`) values (@User, @Provider, @Guest, @Now, @Now)",
                new { User = userId, Provider = guestCart.provider_id, Guest = (string?)null, Now = now }, cancellationToken).ConfigureAwait(false);
            userCart = new CartRow { id = id, provider_id = guestCart.provider_id };
        }

        if (guestCart is null)
        {
            return;
        }

        if ((userCart!.provider_id is not null && guestCart.provider_id == userCart.provider_id) || userCart.provider_id is null)
        {
            var guestProducts = await QueryAsync<CartProductRow>(db, "select * from `cart_products` where `cart_products`.`cart_id` = @Cart and `cart_products`.`cart_id` is not null", new { Cart = guestCart.id }, cancellationToken).ConfigureAwait(false);
            foreach (var guestProduct in guestProducts)
            {
                var userProduct = await FirstAsync<CartProductRow>(db,
                    "select * from `cart_products` where `cart_products`.`cart_id` = @Cart and `cart_products`.`cart_id` is not null and (`provider_product_detail_id` = @Detail) limit 1",
                    new { Cart = userCart.id, Detail = guestProduct.provider_product_detail_id }, cancellationToken).ConfigureAwait(false);
                if (userProduct is null)
                {
                    var now = Now();
                    var id = await InsertAsync(db, "insert into `cart_products` (`provider_product_detail_id`, `cart_id`, `updated_at`, `created_at`) values (@Detail, @Cart, @Now, @Now)",
                        new { Detail = guestProduct.provider_product_detail_id, Cart = userCart.id, Now = now }, cancellationToken).ConfigureAwait(false);
                    userProduct = new CartProductRow { id = id, provider_product_detail_id = guestProduct.provider_product_detail_id };
                }

                var stock = (await FirstAsync<StockRow>(db, "select * from `provider_product_details` where `provider_product_details`.`id` = @Id limit 1",
                    new { Id = guestProduct.provider_product_detail_id }, cancellationToken).ConfigureAwait(false))?.quantity ?? 0;
                var total = (guestProduct.quantity ?? 0) + (userProduct.quantity ?? 0);
                var target = stock >= total ? total : stock;
                if (target != userProduct.quantity)
                {
                    await ExecuteAsync(db, "update `cart_products` set `quantity` = @Quantity, `cart_products`.`updated_at` = @Now where `id` = @Id", new { Quantity = target, Now = Now(), Id = userProduct.id }, cancellationToken).ConfigureAwait(false);
                }

                await ExecuteAsync(db, "delete from `cart_products` where `id` = @Id", new { Id = guestProduct.id }, cancellationToken).ConfigureAwait(false);
            }
        }

        await ExecuteAsync(db, "delete from `carts` where `id` = @Id", new { Id = guestCart.id }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>favGuestAndUser($request, $user)</c>: guest favourites move to the user unless the user already has them.</summary>
    public async Task MergeGuestFavouritesAsync(string guestToken, ulong userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(guestToken);
        await using var db = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        var guestFavourites = await QueryAsync<FavouriteRow>(db, "select * from `favourite_products` where (`guest_token` = @Token and `user_id` is null)", new { Token = guestToken }, cancellationToken).ConfigureAwait(false);
        foreach (var favourite in guestFavourites)
        {
            var existing = await FirstAsync<FavouriteRow>(db,
                "select * from `favourite_products` where (`provider_product_detail_id` = @Detail and `user_id` = @User and `guest_token` is null) limit 1",
                new { Detail = favourite.provider_product_detail_id, User = userId }, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                await ExecuteAsync(db, "delete from `favourite_products` where `id` = @Id", new { Id = favourite.id }, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await ExecuteAsync(db, "update `favourite_products` set `user_id` = @User, `guest_token` = @Guest, `favourite_products`.`updated_at` = @Now where `id` = @Id",
                    new { User = userId, Guest = (string?)null, Now = Now(), Id = favourite.id }, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Dashboard CountryController@update: users and providers with the old code take the new one.</summary>
    public async Task CascadePhoneCodeAsync(string oldCode, string newCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(oldCode);
        ArgumentNullException.ThrowIfNull(newCode);
        await using var db = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        var now = Now();
        await ExecuteAsync(db, "update `users` set `phone_code` = @New, `users`.`updated_at` = @Now where `phone_code` = @Old", new { New = newCode, Now = now, Old = oldCode }, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(db, "update `providers` set `phone_code` = @New, `providers`.`updated_at` = @Now where `phone_code` = @Old", new { New = newCode, Now = now, Old = oldCode }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Dashboard ProductController@updateQuantity: an atomic increment of a (soft-deletable) product detail; 404 when absent.</summary>
    public async Task IncrementProductDetailStockAsync(ulong productId, ulong productDetailId, long amount, CancellationToken cancellationToken)
    {
        await using var db = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        _ = await FirstAsync<StockRow>(db, "select * from `product_details` where `product_id` = @Product and `product_details`.`id` = @Id and `product_details`.`deleted_at` is null limit 1",
            new { Product = productId, Id = productDetailId }, cancellationToken).ConfigureAwait(false) ?? throw new ModelNotFoundException();
        await ExecuteAsync(db, $"update `product_details` set `quantity` = `quantity` + {amount.ToString(CultureInfo.InvariantCulture)}, `product_details`.`updated_at` = @Now where `id` = @Id and `product_details`.`deleted_at` is null",
            new { Now = Now(), Id = productDetailId }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Checkout (Traits\OrderOperation): the provider product detail and the product's FIRST detail are both set to
    /// their read quantity minus <paramref name="quantity"/> (read-then-assign, no lock — Laravel's behaviour).
    /// </summary>
    public async Task AssignCheckoutStockAsync(ulong providerProductDetailId, ulong productId, long quantity, CancellationToken cancellationToken)
    {
        await using var db = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        var detail = await FirstAsync<StockRow>(db, "select * from `provider_product_details` where `provider_product_details`.`id` = @Id limit 1", new { Id = providerProductDetailId }, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(db, "update `provider_product_details` set `quantity` = @Quantity, `provider_product_details`.`updated_at` = @Now where `provider_product_details`.`id` = @Id",
            new { Quantity = (detail?.quantity ?? 0) - quantity, Now = Now(), Id = providerProductDetailId }, cancellationToken).ConfigureAwait(false);
        var first = await FirstAsync<StockRow>(db, "select * from `product_details` where `product_id` = @Product and `product_details`.`deleted_at` is null limit 1", new { Product = productId }, cancellationToken).ConfigureAwait(false);
        if (first is not null)
        {
            await ExecuteAsync(db, "update `product_details` set `quantity` = @Quantity, `product_details`.`updated_at` = @Now where `id` = @Id",
                new { Quantity = (first.quantity ?? 0) - quantity, Now = Now(), Id = first.id }, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Checkout: <c>Coupon::where('code', $code)-&gt;increment('num_of_used', 1)</c>.</summary>
    public async Task IncrementCouponUsageAsync(string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        await using var db = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(db, "update `coupons` set `num_of_used` = `num_of_used` + 1, `coupons`.`updated_at` = @Now where `code` = @Code", new { Now = Now(), Code = code }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Client WalletController@charge in one transaction: firstOrCreate the wallet, ledger row with balance before/after,
    /// then the balance (PHP float arithmetic on the stored value; <paramref name="amount"/> stored as received).
    /// Returns the ledger row id.
    /// </summary>
    public async Task<ulong> ChargeWalletAsync(ulong userId, string amount, string? transactionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(amount);
        var add = double.Parse(amount, CultureInfo.InvariantCulture);
        await using var db = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await db.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var wallet = await FirstAsync<WalletRow>(db, "select * from `wallets` where `user_id` = @User and (`user_id` = @User) limit 1", new { User = userId }, cancellationToken, transaction).ConfigureAwait(false);
        if (wallet is null)
        {
            var now = Now();
            var id = await InsertAsync(db, "insert into `wallets` (`user_id`, `updated_at`, `created_at`) values (@User, @Now, @Now)", new { User = userId, Now = now }, cancellationToken, transaction).ConfigureAwait(false);
            wallet = new WalletRow { id = id };
        }

        var balance = wallet.balance ?? 0;
        var ledger = await InsertAsync(db,
            "insert into `wallet_transactions` (`user_id`, `type`, `balance_before`, `balance_after`, `amount`, `wallet_id`, `transaction_id`, `updated_at`, `created_at`) values (@User, @Type, @Before, @After, @Amount, @Wallet, @Transaction, @Now, @Now)",
            new { User = userId, Type = "charge", Before = balance, After = balance + add, Amount = amount, Wallet = wallet.id, Transaction = transactionId, Now = Now() }, cancellationToken, transaction).ConfigureAwait(false);
        if (balance + add != balance)
        {
            await ExecuteAsync(db, "update `wallets` set `balance` = @Balance, `wallets`.`updated_at` = @Now where `id` = @Id", new { Balance = balance + add, Now = Now(), Id = wallet.id }, cancellationToken, transaction).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ledger;
    }

    private string Now() => TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Riyadh).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private async Task<T?> FirstAsync<T>(DbConnection db, string sql, object args, CancellationToken ct, DbTransaction? tx = null)
    {
        OnSql?.Invoke(sql);
        return await db.QueryFirstOrDefaultAsync<T>(new CommandDefinition(sql, args, tx, cancellationToken: ct)).ConfigureAwait(false);
    }

    private async Task<List<T>> QueryAsync<T>(DbConnection db, string sql, object args, CancellationToken ct)
    {
        OnSql?.Invoke(sql);
        return (await db.QueryAsync<T>(new CommandDefinition(sql, args, cancellationToken: ct)).ConfigureAwait(false)).ToList();
    }

    private async Task ExecuteAsync(DbConnection db, string sql, object args, CancellationToken ct, DbTransaction? tx = null)
    {
        OnSql?.Invoke(sql);
        await db.ExecuteAsync(new CommandDefinition(sql, args, tx, cancellationToken: ct)).ConfigureAwait(false);
    }

    private async Task<ulong> InsertAsync(DbConnection db, string sql, object args, CancellationToken ct, DbTransaction? tx = null)
    {
        OnSql?.Invoke(sql);
        return await db.ExecuteScalarAsync<ulong>(new CommandDefinition(sql + "; select last_insert_id()", args, tx, cancellationToken: ct)).ConfigureAwait(false);
    }

#pragma warning disable IDE1006, SA1300 // Dapper maps snake_case columns onto these row shapes.
    private sealed class CartRow
    {
        public ulong id { get; set; }

        public ulong? provider_id { get; set; }
    }

    private sealed class CartProductRow
    {
        public ulong id { get; set; }

        public ulong? provider_product_detail_id { get; set; }

        public long? quantity { get; set; }
    }

    private sealed class StockRow
    {
        public ulong id { get; set; }

        public long? quantity { get; set; }
    }

    private sealed class FavouriteRow
    {
        public ulong id { get; set; }

        public ulong? provider_product_detail_id { get; set; }
    }

    private sealed class WalletRow
    {
        public ulong id { get; set; }

        public double? balance { get; set; }
    }
#pragma warning restore IDE1006, SA1300
}
