<?php
/**
 * Records how Laravel 8 parses request input (S-006): PHP's SAPI field-name parsing (parse_str rules, identical for
 * urlencoded and multipart field names), Illuminate\Http\Request (input source merge, JSON bag), Symfony's method
 * override, and the app's TrimStrings + ConvertEmptyStringsToNull middleware.
 * Usage: php request-parity-probe.php <path-to-Ewan-Laravel> <cases.json> <output.json>
 */
[$script, $laravel, $casesFile, $out] = $argv + array_fill(0, 4, null);
if ($out === null) { fwrite(STDERR, "usage: php request-parity-probe.php laravel cases.json out.json\n"); exit(2); }
require $laravel . '/vendor/autoload.php';

use Illuminate\Http\Request;
use Symfony\Component\HttpFoundation\Request as SymfonyRequest;

function pairs_to_array(array $pairs): array {
    $qs = implode('&', array_map(fn($p) => rawurlencode($p[0]) . '=' . rawurlencode($p[1]), $pairs));
    parse_str($qs, $result);
    return $result;
}

/** Encodes PHP values without losing array key order/types: maps become {"map": [[key, value], ...]}. */
function encode($value) {
    if (is_array($value)) {
        $entries = [];
        foreach ($value as $k => $v) { $entries[] = [is_int($k) ? $k : (string) $k, encode($v)]; }
        return ['map' => $entries];
    }
    // Floats are tagged so the comparison is type-exact (5 vs 5.0 matters to PHP and to JSON output).
    return is_float($value) ? ['float' => $value] : $value;
}

SymfonyRequest::enableHttpMethodParameterOverride();
$results = [];
foreach (json_decode(file_get_contents($casesFile), true) as $case) {
    $query = pairs_to_array($case['query'] ?? []);
    $server = ['REQUEST_METHOD' => $case['method']];
    foreach ($case['headers'] ?? [] as [$name, $value]) { $server['HTTP_' . strtoupper(str_replace('-', '_', $name))] = $value; }
    $post = [];
    $content = null;
    switch ($case['kind']) {
        case 'form': $server['CONTENT_TYPE'] = 'application/x-www-form-urlencoded'; $post = pairs_to_array($case['body'] ?? []); break;
        case 'multipart': $server['CONTENT_TYPE'] = 'multipart/form-data; boundary=x'; $post = pairs_to_array($case['body'] ?? []); break;
        case 'json': $server['CONTENT_TYPE'] = 'application/json'; $content = $case['json']; break;
    }
    $uri = '/probe' . ($query ? '?' . http_build_query($query) : '');
    $symfony = SymfonyRequest::create($uri, $case['method'], $post, [], [], $server, $content);
    $symfony->query->replace($query);
    $request = Request::createFromBase($symfony);
    $entry = [];
    try {
        $handled = (new App\Http\Middleware\TrimStrings())->handle($request, fn($r) =>
            (new Illuminate\Foundation\Http\Middleware\ConvertEmptyStringsToNull())->handle($r, fn($r2) => $r2));
        $entry['method'] = $handled->getMethod();
        $entry['all'] = encode($handled->all());
    } catch (Throwable $e) {
        $entry['error'] = get_class($e);
    }
    $results[$case['id']] = $entry;
}
file_put_contents($out, json_encode(['recordedWith' => 'PHP ' . PHP_VERSION . ' / Laravel ' . Illuminate\Foundation\Application::VERSION, 'cases' => $results],
    JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRESERVE_ZERO_FRACTION) . "\n");
echo "wrote {$out}\n";
