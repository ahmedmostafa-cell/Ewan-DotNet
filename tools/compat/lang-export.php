<?php
// S-008: exports Ewan-Laravel resources/lang/{ar,en}/*.php to src/Ewan.Application/Localization/Lang/{locale}.json
// ({ "<group>": <array> }) exactly as Laravel's translator loads them. The app is booted because validation.php
// calls config()/trans() at load time; each locale is loaded with that locale active, as in a request.
// Usage: php -d xdebug.mode=off tools/compat/lang-export.php <laravel-root> <out-dir>
[$script, $laravel, $out] = $argv;
require $laravel . '/vendor/autoload.php';
$app = require $laravel . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();
foreach (['ar', 'en'] as $locale) {
    app()->setLocale($locale);
    $groups = [];
    $files = glob("$laravel/resources/lang/$locale/*.php");
    sort($files);
    foreach ($files as $file) {
        $group = basename($file, '.php');
        $groups[$group] = app('translator')->getLoader()->load($locale, $group, '*');
    }
    $json = json_encode($groups, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRETTY_PRINT | JSON_PRESERVE_ZERO_FRACTION);
    if ($json === false) { fwrite(STDERR, json_last_error_msg()); exit(1); }
    file_put_contents("$out/$locale.json", str_replace("\r\n", "\n", $json) . "\n");
    echo "$locale: " . implode(',', array_keys($groups)) . "\n";
}
