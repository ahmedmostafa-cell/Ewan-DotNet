<?php
// S-011 multipart probe router (run by php -S): boots Ewan-Laravel and dumps how PHP (rfc1867) + Symfony + Laravel
// see the uploaded files of the request. Never stores files.
$laravel = getenv('EWAN_LARAVEL');
require $laravel . '/vendor/autoload.php';
$app = require $laravel . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();

$request = Illuminate\Http\Request::capture();

$describe = function ($value) use (&$describe) {
    if ($value instanceof Symfony\Component\HttpFoundation\File\UploadedFile) {
        return ['file' => $value->getClientOriginalName(), 'clientMime' => $value->getClientMimeType(), 'size' => $value->isValid() ? $value->getSize() : 0,
            'error' => $value->getError(), 'valid' => $value->isValid()];
    }
    if (is_array($value)) {
        $out = [];
        foreach ($value as $k => $v) { $out[] = [$k, $describe($v)]; }
        return ['array' => $out];
    }
    return ['scalar' => $value];
};

$raw = [];
foreach ($_FILES as $name => $info) {
    $raw[$name] = ['name' => $info['name'], 'type' => $info['type'], 'error' => $info['error'], 'size' => $info['size']];
}

header('Content-Type: application/json');
echo json_encode([
    'rawFiles' => $raw,
    'allFiles' => $describe($request->allFiles()),
    'all' => $describe($request->all()),
    'hasFile' => ['image' => $request->hasFile('image'), 'avatar' => $request->hasFile('avatar')],
], JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
