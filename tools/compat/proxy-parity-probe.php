<?php
// S-010: records $request->ip() after Ewan's TrustProxies middleware (fideloper 4 + Symfony) for trusted-proxy
// settings x REMOTE_ADDR x X-Forwarded-For — the identity of the rate limiter on routes without auth:api (D26).
// Usage: php -d xdebug.mode=off tools/compat/proxy-parity-probe.php <laravel-root> <out.json>
[$script, $laravel, $out] = $argv;
require $laravel . '/vendor/autoload.php';
$app = require $laravel . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();

use Illuminate\Http\Request;

$settings = [null, '*', '127.0.0.1', '127.0.0.1,10.0.0.0/8', '10.0.0.0/8'];
$requests = [
    ['remote' => '127.0.0.1', 'xff' => null],
    ['remote' => '127.0.0.1', 'xff' => '203.0.113.7'],
    ['remote' => '127.0.0.1', 'xff' => '198.51.100.1, 10.1.2.3'],
    ['remote' => '127.0.0.1', 'xff' => '198.51.100.1, 203.0.113.7, 10.1.2.3'],
    ['remote' => '10.9.9.9', 'xff' => '203.0.113.7'],
    ['remote' => '203.0.113.50', 'xff' => '198.51.100.1'],
    ['remote' => '127.0.0.1', 'xff' => 'not-an-ip, 203.0.113.7'],
    ['remote' => '::1', 'xff' => '2001:db8::5'],
];
$result = ['php' => PHP_VERSION, 'laravel' => app()->version(), 'cases' => []];
foreach ($settings as $setting) {
    config(['trustedproxy.proxies' => $setting === null ? null : (str_contains($setting, ',') ? explode(',', $setting) : $setting)]);
    foreach ($requests as $r) {
        $server = ['REMOTE_ADDR' => $r['remote']];
        if ($r['xff'] !== null) {
            $server['HTTP_X_FORWARDED_FOR'] = $r['xff'];
        }
        $request = Request::create('http://ewan.test/api/client/countries', 'GET', [], [], [], $server);
        $ip = app(App\Http\Middleware\TrustProxies::class)->handle($request, fn ($req) => $req->ip());
        $result['cases'][] = ['trusted' => $setting, 'remote' => $r['remote'], 'xff' => $r['xff'], 'ip' => $ip];
    }
}
file_put_contents($out, str_replace("\r\n", "\n", json_encode($result, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES)) . "\n");
echo "wrote " . count($result['cases']) . " cases\n";
