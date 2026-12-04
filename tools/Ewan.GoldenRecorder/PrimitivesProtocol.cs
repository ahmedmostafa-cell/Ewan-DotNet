using System.Text.Json;
using System.Text.Json.Nodes;
using Ewan.Golden;
using Ewan.Golden.Database;
using Ewan.Golden.Json;

namespace Ewan.GoldenRecorder;

/// <summary>
/// Design S-014: records the SQL (DB::listen) and the row-level effect of origin/release's shared write paths, run as
/// php-fpm's user inside the Laravel container on the "full" seed (+ a per-case fixture). The .NET primitives are
/// compared against tests/Ewan.ContractTests/Writes/primitives.recorded.json.
/// </summary>
internal static class PrimitivesProtocol
{
    private const string Bootstrap = "require 'vendor/autoload.php'; $app = require 'bootstrap/app.php'; $app->make(Illuminate\\Contracts\\Console\\Kernel::class)->bootstrap(); "
        + "$log = []; \\DB::listen(function ($q) use (&$log) { $log[] = ['sql' => $q->sql, 'bindings' => array_map(fn ($b) => is_object($b) ? (string) $b : $b, $q->bindings)]; }); ";

    public static readonly (string Name, string Fixture, string Php)[] Cases =
    [
        ("merge-cart-into-existing", "", "(new class { use App\\Traits\\Cart; })->addGuestDataToUserCart(['guest_token' => 'guest-device-0001', 'user_id' => 3]);"),
        ("merge-cart-creates-user-cart", "", "(new class { use App\\Traits\\Cart; })->addGuestDataToUserCart(['guest_token' => 'guest-device-0001', 'user_id' => 4]);"),
        ("merge-cart-capped-by-stock", "UPDATE provider_product_details SET quantity = 2 WHERE id = 1;", "(new class { use App\\Traits\\Cart; })->addGuestDataToUserCart(['guest_token' => 'guest-device-0001', 'user_id' => 3]);"),
        ("merge-cart-unknown-guest", "", "(new class { use App\\Traits\\Cart; })->addGuestDataToUserCart(['guest_token' => 'no-such-guest', 'user_id' => 3]);"),
        ("merge-favourites", "INSERT INTO favourite_products (id, user_id, guest_token, provider_product_id, provider_product_detail_id, created_at, updated_at) VALUES (9, NULL, 'guest-device-0001', 1, 1, '2025-01-01 00:00:00', '2025-01-01 00:00:00');",
            "favGuestAndUser(['guest_token' => 'guest-device-0001'], (new App\\Models\\User())->forceFill(['id' => 3]));"),
        ("phone-code-cascade", "", "App\\Models\\User::where('phone_code', '966')->update(['phone_code' => '967']); App\\Models\\Provider::where('phone_code', '966')->update(['phone_code' => '967']);"),
        ("stock-increment", "", "App\\Models\\ProductDetail::where('product_id', 1)->findOrFail(1)->increment('quantity', 5);"),
        ("checkout-stock-assign", "",
            "$op = new App\\Models\\OrderItem(['provider_product_detail_id' => 1]); $op->providerProductDetail()->update(['quantity' => ($op->providerProductDetail->quantity - 2)]); "
            + "$pq = App\\Models\\ProductDetail::where('product_id', 1)->first(); if ($pq) { $pq->update(['quantity' => ($pq->quantity - 2)]); }"),
        ("coupon-usage", "", "App\\Models\\Coupon::where('code', 'WELCOME10')->increment('num_of_used', 1);"),
        ("wallet-charge-existing", "", Charge(3, "100", "chg_probe_0001")),
        ("wallet-charge-creates-wallet", "", Charge(7, "40.25", "chg_probe_0002")),
    ];

    public static async Task<int> RunAsync(LaravelTarget laravel, string repo, string seedSql, CancellationToken ct)
    {
        var results = new JsonArray();
        foreach (var (name, fixture, php) in Cases)
        {
            await laravel.ResetAsync(seedSql + "\n" + fixture, ct).ConfigureAwait(false);
            await using var connection = await laravel.OpenDatabaseAsync(ct).ConfigureAwait(false);
            var before = await DatabaseSnapshot.TakeAsync(connection, ct).ConfigureAwait(false);
            var script = "cd /var/www/html && php -r " + Quote(Bootstrap + php + " echo json_encode($log);");
            var run = await laravel.ExecAsync(["su", "-s", "/bin/sh", "www-data", "-c", script], ct).ConfigureAwait(false);
            if (run.ExitCode != 0)
            {
                throw new InvalidOperationException($"{name}: php failed ({run.ExitCode}) {run.Stderr}");
            }

            var after = await DatabaseSnapshot.TakeAsync(connection, ct).ConfigureAwait(false);
            results.Add(new JsonObject
            {
                ["name"] = name,
                ["fixture"] = fixture,
                ["sql"] = JsonNode.Parse(run.Stdout.Trim()),
                ["changes"] = JsonSerializer.SerializeToNode(DbDiffer.Diff(before, after), CanonicalJson.Options),
            });
            Console.WriteLine($"recorded primitive {name}");
        }

        var path = Path.Combine(repo, "tests", "Ewan.ContractTests", "Writes", "primitives.recorded.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var document = new JsonObject { ["laravelRef"] = laravel.LaravelRef, ["seed"] = "full", ["cases"] = results };
        await File.WriteAllTextAsync(path, CanonicalJson.Write(document) + "\n", ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Client WalletController@charge with auth('api')->id() replaced by the user id.</summary>
    private static string Charge(int userId, string amount, string transactionId) =>
        $"\\DB::beginTransaction(); $userWallet = App\\Models\\wallet::where('user_id', {userId})->firstOrCreate(['user_id' => {userId}]); "
        + $"$charge = App\\Models\\walletTransaction::create(['user_id' => {userId}, 'type' => 'charge', 'balance_before' => $userWallet->balance ? $userWallet->balance : 0, "
        + $"'balance_after' => $userWallet->balance + {amount}, 'amount' => '{amount}', 'wallet_id' => $userWallet->id, 'transaction_id' => '{transactionId}']); "
        + $"$userWallet->update(['balance' => $userWallet->balance + {amount}]); \\DB::commit();";

    private static string Quote(string text) => "'" + text.Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";
}
