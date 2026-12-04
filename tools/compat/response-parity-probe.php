<?php
/**
 * Records Laravel 8's response-side behaviour (S-007) by booting the real Ewan-Laravel app:
 *  - json:  exact bytes of response()->json() for a corpus of PHP values (json_encode, flags 0, serialize_precision)
 *  - pages: exact bytes of JsonResource::collection(LengthAwarePaginator)->additional()->toResponse() (ar/en labels)
 *  - dates: Carbon format(), toJSON() and diffForHumans() (ar/en) with a frozen "now", app timezone Asia/Riyadh.
 * Usage: php response-parity-probe.php <path-to-Ewan-Laravel> <output.json>
 */
[$script, $laravel, $out] = $argv + array_fill(0, 3, null);
if ($out === null) { fwrite(STDERR, "usage: php response-parity-probe.php laravel out.json\n"); exit(2); }
require $laravel . '/vendor/autoload.php';
$app = require $laravel . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();

use Carbon\Carbon;
use Illuminate\Http\Request;
use Illuminate\Http\Resources\Json\JsonResource;
use Illuminate\Pagination\LengthAwarePaginator;
use Illuminate\Pagination\Paginator;

$result = ['recordedWith' => 'PHP ' . PHP_VERSION . ' / Laravel ' . $app->version() . ' / Carbon ' . \Composer\InstalledVersions::getVersion('nesbot/carbon') . ' / tz ' . config('app.timezone')];

// ---- json_encode corpus (as response()->json would send it)
$json = [
  'ints' => [0, 5, -3, 2147483648, PHP_INT_MAX],
  'floats' => [0.0, 15.0, -2.0, 1.5, 0.1 + 0.2, 12.345, 999999.99, 1e15, 1e16, 1.0e25, 0.0001, 0.00001, 1.0e-7, 123456789.123, 46.6753],
  'strings' => ['plain', 'مرحبا', 'a/b', 'q"uote', "line\nbreak", "tab\t", 'back\slash', '<tag>&amp;', "\u{1F600}", ''],
  'literals' => [true, false, null],
  'empty' => [],
  'list' => [1, 2],
  'keyed_from_one' => [1 => 'a', 2 => 'b'],
  'sparse' => [0 => 'a', 2 => 'b'],
  'string_keys' => ['x' => 1, 'y' => [ 'z' => null ]],
  'numeric_string_keys' => ['5' => 'five', '05' => 'oh-five'],
];
foreach ($json as $name => $value) {
  $result['json'][$name] = response()->json($value)->getContent();
}
$result['jsonContentType'] = response()->json([])->headers->get('Content-Type');

// ---- paginated resource collections
foreach ([['total' => 23, 'perPage' => 10, 'page' => 2], ['total' => 3, 'perPage' => 15, 'page' => 1], ['total' => 0, 'perPage' => 15, 'page' => 1],
          ['total' => 200, 'perPage' => 10, 'page' => 1], ['total' => 200, 'perPage' => 10, 'page' => 10], ['total' => 200, 'perPage' => 10, 'page' => 20],
          ['total' => 130, 'perPage' => 10, 'page' => 7]] as $case) {
  foreach (['ar', 'en'] as $locale) {
    $app->setLocale($locale);
    $request = Request::create('http://ewan.test/api/client/orders?page=' . $case['page'] . '&keyword=x');
    $app->instance('request', $request);
    $items = array_map(fn($i) => ['id' => $i], range(($case['page'] - 1) * $case['perPage'] + 1, min($case['total'], $case['page'] * $case['perPage'])));
    if ($case['total'] === 0) { $items = []; }
    $paginator = new LengthAwarePaginator($items, $case['total'], $case['perPage'], $case['page'], ['path' => Paginator::resolveCurrentPath()]);
    $key = "t{$case['total']}_pp{$case['perPage']}_p{$case['page']}_{$locale}";
    $result['pages'][$key] = JsonResource::collection($paginator)->additional(['status' => 'success', 'message' => ''])->toResponse($request)->getContent();
  }
}

// ---- dates
date_default_timezone_set(config('app.timezone'));
$now = Carbon::create(2026, 12, 4, 15, 30, 0, 'Asia/Riyadh');
Carbon::setTestNow($now);
$moment = Carbon::create(2026, 3, 5, 9, 7, 3, 'Asia/Riyadh')->addMicroseconds(123456);
foreach (['Y-m-d', 'H:i', 'H:i a', 'Y-m-d h:i A', 'Y-m-d H:i', 'd/m/Y', 'M d, Y H:i', 'Y-m-d H:i:s'] as $format) {
  $result['formats'][$format] = $moment->format($format);
}
$result['toJSON'] = $moment->toJSON();
$deltas = ['0s' => 0, '1s' => -1, '30s' => -30, '59s' => -59, '1m' => -60, '2m' => -120, '3m' => -180, '10m' => -600, '11m' => -660, '59m' => -3540,
           '1h' => -3600, '2h' => -7200, '5h' => -18000, '23h' => -82800, '1d' => -86400, '2d' => -172800, '6d' => -518400, '7d' => -604800,
           '13d' => -1123200, '14d' => -1209600, '30d' => -2592000, '31d' => -2678400, '62d' => -5356800, '364d' => -31449600, '365d' => -31536000,
           '800d' => -69120000, '+5m' => 300, '+2d' => 172800];
foreach (['ar', 'en'] as $locale) {
  foreach ($deltas as $name => $seconds) {
    $result['diffForHumans'][$locale][$name] = $now->copy()->addSeconds($seconds)->locale($locale)->diffForHumans();
  }
}
// calendar-borrowing edge cases (month ends, year boundary, leap years)
$pairs = [['2026-01-31 10:00:00', '2026-03-01 09:00:00'], ['2025-12-31 00:00:00', '2026-01-01 00:00:00'], ['2025-03-10 00:00:00', '2026-02-05 00:00:00'],
          ['2024-02-29 12:00:00', '2025-02-28 11:00:00'], ['2026-03-31 00:00:00', '2026-04-30 00:00:00'], ['2026-01-15 23:59:59', '2026-02-15 00:00:00'],
          ['2026-05-31 18:00:00', '2026-06-30 17:00:00'], ['2026-01-01 00:00:00', '2026-01-01 00:00:00']];
foreach ($pairs as [$from, $to]) {
  foreach (['ar', 'en'] as $locale) {
    // Ewan calls diffForHumans() relative to now (no argument) — freeze now to the case's "now".
    Carbon::setTestNow(Carbon::parse($to, 'Asia/Riyadh'));
    $result['calendarDiffs'][] = ['from' => $from, 'now' => $to, 'locale' => $locale,
      'text' => Carbon::parse($from, 'Asia/Riyadh')->locale($locale)->diffForHumans()];
  }
}
file_put_contents($out, json_encode($result, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES) . "\n");
echo "wrote {$out}\n";
