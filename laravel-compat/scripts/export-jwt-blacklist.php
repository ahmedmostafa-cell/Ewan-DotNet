<?php
/*
 * Ewan .NET migration, design D11 step 1 — export the file-cache JWT blacklist to Redis.
 *
 * Run INSIDE the running Laravel container (before and immediately before the container is replaced):
 *     php export-jwt-blacklist.php /var/www/html
 * Idempotent (SADD). Reads storage/framework/cache/data: tymon's file revocations are files named sha1(jti) whose
 * content is "9999999999" + serialize('forever'). Each name is added to {REDIS_PREFIX}{CACHE_PREFIX}:ewan:jwt:legacy-sha1
 * in the Redis cache connection. Prints counts only — never token data.
 */
[$script, $root] = $argv + [null, '/var/www/html'];
require $root . '/vendor/autoload.php';
$app = require $root . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();

$directory = storage_path('framework/cache/data');
$forever = '9999999999' . serialize('forever');
$members = [];
$scanned = 0;
if (is_dir($directory)) {
    foreach (new RecursiveIteratorIterator(new RecursiveDirectoryIterator($directory, FilesystemIterator::SKIP_DOTS)) as $file) {
        $scanned++;
        if ($file->isFile() && preg_match('/^[0-9a-f]{40}$/', $file->getFilename()) && file_get_contents($file->getPathname()) === $forever) {
            $members[] = $file->getFilename();
        }
    }
}

$key = config('cache.prefix') . ':ewan:jwt:legacy-sha1';
$redis = Illuminate\Support\Facades\Redis::connection(config('cache.stores.redis.connection', 'cache'));
foreach (array_chunk($members, 500) as $chunk) {
    $redis->sadd($key, ...$chunk);
}

echo json_encode(['scanned' => $scanned, 'revocations' => count($members), 'setSize' => (int) $redis->scard($key)]), "\n";
