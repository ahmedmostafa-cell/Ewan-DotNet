<?php
// S-011: sends exact multipart bodies to `php -S` (router.php boots Ewan-Laravel) and records PHP's rfc1867 + Laravel's
// view of the uploaded files. Limits are shrunk (upload_max_filesize=1K, max_file_uploads=3) to exercise the same
// rules production applies at 20M / 20.
// Usage: php tools/compat/multipart-probe/probe.php <laravel-root> <out.json>
[$script, $laravel, $out] = $argv;
$port = 18765;
$router = __DIR__ . '/router.php';
$cmd = sprintf('%s -d upload_max_filesize=1K -d max_file_uploads=3 -d display_errors=0 -d xdebug.mode=off -S 127.0.0.1:%d %s', escapeshellarg(PHP_BINARY), $port, escapeshellarg($router));
$env = array_merge(getenv(), ['EWAN_LARAVEL' => $laravel]);
$server = proc_open(PHP_OS_FAMILY === 'Windows' ? $cmd : 'exec ' . $cmd, [1 => ['file', 'php://stderr', 'w'], 2 => ['file', 'php://stderr', 'w']], $pipes, null, $env);
usleep(1500000);

$boundary = 'ewan-probe-boundary';
$png = base64_decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==');
$part = function (string $name, ?string $filename, string $content, ?string $type = 'image/png') {
    $disposition = 'Content-Disposition: form-data; name="' . $name . '"' . ($filename === null ? '' : '; filename="' . $filename . '"');
    return $disposition . "\r\n" . ($type !== null && $filename !== null ? "Content-Type: $type\r\n" : '') . "\r\n" . $content . "\r\n";
};
$cases = [
    'single' => [['image', 'photo.png', $png]],
    'list' => [['images[]', 'a.png', $png], ['images[]', 'b.png', $png]],
    'keyed' => [['media[ar]', 'ar.png', $png], ['media[en]', 'en.png', $png]],
    'nested' => [['files[0][file]', 'x.png', $png], ['files[0][title]', null, 'caption']],
    'empty-filename' => [['avatar', '', '']],
    'client-paths' => [['image', 'C:\\fakepath\\pic.png', $png], ['doc', 'dir/sub/file.png', $png]],
    'text-then-file' => [['image', null, 'text-value'], ['image', 'photo.png', $png]],
    'file-then-text' => [['image', 'photo.png', $png], ['image', null, 'text-value']],
    'oversize' => [['image', 'big.png', str_repeat('x', 2048)]],
    'no-content-type' => [['image', 'raw.bin', 'abc', null]],
    'mangled-name' => [['pic.one', 'p.png', $png], ['pic two', 'q.png', $png]],
    'over-max-files' => [['f[]', '1.png', $png], ['f[]', '2.png', $png], ['f[]', '3.png', $png], ['f[]', '4.png', $png]],
    'unicode-name' => [['image', 'صورة.png', $png]],
];
$result = ['php' => PHP_VERSION, 'limits' => ['upload_max_filesize' => '1K', 'max_file_uploads' => 3], 'cases' => []];
foreach ($cases as $name => $parts) {
    $body = '';
    foreach ($parts as $p) {
        $body .= '--' . $boundary . "\r\n" . $part($p[0], $p[1], $p[2], array_key_exists(3, $p) ? $p[3] : 'image/png');
    }
    $body .= '--' . $boundary . "--\r\n";
    $context = stream_context_create(['http' => ['method' => 'POST', 'header' => "Content-Type: multipart/form-data; boundary=$boundary\r\nAccept: application/json\r\n", 'content' => $body, 'ignore_errors' => true]]);
    $response = file_get_contents("http://127.0.0.1:$port/api/x", false, $context);
    $result['cases'][] = ['name' => $name, 'contentType' => "multipart/form-data; boundary=$boundary", 'bodyBase64' => base64_encode($body), 'laravel' => json_decode($response, true)];
}
// proc_terminate does not reach php -S's process on Windows: kill by pid, then close the handle.
$status = proc_get_status($server);
if (PHP_OS_FAMILY === 'Windows') { exec('taskkill /F /T /PID ' . (int) $status['pid'] . ' >NUL 2>&1'); } else { proc_terminate($server); }
proc_close($server);
file_put_contents($out, str_replace("\r\n", "\n", json_encode($result, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE)) . "\n");
echo 'wrote ' . count($result['cases']) . " cases\n";
