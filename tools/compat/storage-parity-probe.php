<?php
// S-011: records Laravel's upload/storage behaviour with origin/release helpers (app/Http/helpers.php) on a temp root:
//  - UploadedFile mime / guessExtension / hashName shape for the formats Ewan accepts
//  - uploadImg: stored path, name, stored format, dimensions, whether bytes were re-encoded; GIF rule
//  - uploadFile: stored path and name
//  - public_storage_url for disk local/public x APP_URL with/without trailing slash x request host
//  - permissions of created directories/files
// Usage: php -d xdebug.mode=off tools/compat/storage-parity-probe.php <laravel-root> <release-helpers.php> <out.json>
[$script, $laravel, $releaseHelpers, $out] = $argv;
require $laravel . '/vendor/autoload.php';
$app = require $laravel . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();

use Illuminate\Http\Request;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\Storage;

// The release helpers (the deployed code) replace the working-tree ones for this probe.
$code = file_get_contents($releaseHelpers);
$names = [];
preg_match_all('/^\s*function\s+([a-zA-Z_0-9]+)\s*\(/m', $code, $names);
foreach (['uploadImg', 'uploadFile', 'uploadGIFImg', 'public_storage_url'] as $needed) {
    if (! in_array($needed, $names[1], true)) { fwrite(STDERR, "release helpers lack $needed\n"); exit(1); }
}
// Load only the functions we probe, renamed, so the working-tree helpers do not collide.
$prefixed = preg_replace('/\b(uploadImg|uploadFile|uploadGIFImg|public_storage_url)\s*\(/', 'rel_$1(', $code);
$prefixed = preg_replace("/if \\(!function_exists\\('rel_[a-z_]+'\\)\\) \\{/", 'if (true) {', $prefixed);
$tmpHelpers = sys_get_temp_dir() . '/ewan-release-helpers-' . getmypid() . '.php';
// Keep only the four function definitions (and their guards) to avoid redeclaring the rest.
$keep = '';
foreach (['rel_uploadImg', 'rel_uploadFile', 'rel_uploadGIFImg', 'rel_public_storage_url'] as $fn) {
    // Top-level functions end at a column-0 brace; the guarded storage helper at a 2-space one.
    $end = $fn === 'rel_public_storage_url' ? '\n  \}\n' : '\n\}\n';
    if (! preg_match('/function\s+' . $fn . '\s*\(.*?' . $end . '/s', $prefixed, $m)) {
        fwrite(STDERR, "cannot extract $fn\n"); exit(1);
    }
    $keep .= $m[0] . "\n";
}
file_put_contents($tmpHelpers, "<?php\nuse Illuminate\\Support\\Facades\\Storage;\nuse Illuminate\\Support\\Str;\nuse Intervention\\Image\\Facades\\Image;\n" . $keep);
require $tmpHelpers;

$root = sys_get_temp_dir() . '/ewan-storage-probe-' . getmypid();
@mkdir($root, 0777, true);
$samples = $root . '/samples';
@mkdir($samples, 0777, true);

function sample(string $path, callable $write): string { $write($path); return $path; }
$img = function (int $w, int $h, bool $alpha = false) {
    $im = imagecreatetruecolor($w, $h);
    if ($alpha) { imagesavealpha($im, true); imagefill($im, 0, 0, imagecolorallocatealpha($im, 0, 0, 0, 127)); }
    for ($x = 0; $x < $w; $x++) { imagesetpixel($im, $x, $x % $h, imagecolorallocate($im, ($x * 7) % 256, 120, 200)); }
    return $im;
};
$files = [
    'photo.jpg' => sample("$samples/photo.jpg", fn ($p) => imagejpeg($img(30, 20), $p, 95)),
    'photo.png' => sample("$samples/photo.png", fn ($p) => imagepng($img(17, 9, true), $p)),
    'photo.webp' => sample("$samples/photo.webp", fn ($p) => imagewebp($img(12, 12), $p, 80)),
    'anim.gif' => sample("$samples/anim.gif", fn ($p) => imagegif($img(8, 8), $p)),
    'photo.bmp' => sample("$samples/photo.bmp", fn ($p) => imagebmp($img(5, 4), $p)),
    'wrong-ext.png' => sample("$samples/wrong-ext.png", fn ($p) => imagejpeg($img(6, 6), $p)),
    'doc.pdf' => sample("$samples/doc.pdf", fn ($p) => file_put_contents($p, "%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n")),
    'notes.txt' => sample("$samples/notes.txt", fn ($p) => file_put_contents($p, "plain text\n")),
    'icon.svg' => sample("$samples/icon.svg", fn ($p) => file_put_contents($p, '<?xml version="1.0"?><svg xmlns="http://www.w3.org/2000/svg" width="4" height="4"><rect width="4" height="4"/></svg>')),
    'empty.dat' => sample("$samples/empty.dat", fn ($p) => file_put_contents($p, '')),
    'random.bin' => sample("$samples/random.bin", fn ($p) => file_put_contents($p, "\x00\x01\x02\xff\xfe\x10binary\x00\x00")),
];
$result = ['php' => PHP_VERSION, 'laravel' => app()->version(), 'gd' => gd_info()['GD Version'], 'files' => []];

foreach ($files as $original => $path) {
    $upload = new UploadedFile($path, $original, null, null, true);
    $hash = $upload->hashName();
    $result['files'][$original] = [
        'bytesBase64' => base64_encode(file_get_contents($path)),
        'mime' => $upload->getMimeType(),
        'clientExtension' => $upload->getClientOriginalExtension(),
        'guessedExtension' => $upload->guessExtension(),
        'hashNameShape' => preg_replace('/^[A-Za-z0-9]{40}/', '{40}', $hash),
    ];
}

function modes(string $root): array {
    $out = [];
    foreach (new RecursiveIteratorIterator(new RecursiveDirectoryIterator($root, FilesystemIterator::SKIP_DOTS), RecursiveIteratorIterator::SELF_FIRST) as $f) {
        $out[] = [str_replace('\\', '/', substr($f->getPathname(), strlen($root) + 1)), $f->isDir() ? 'dir' : 'file', substr(sprintf('%o', $f->getPerms()), -4)];
    }
    return $out;
}

foreach (['local', 'public'] as $disk) {
    $diskRoot = "$root/disk-$disk";
    config(['filesystems.default' => $disk, "filesystems.disks.$disk.root" => $diskRoot]);
    Storage::forgetDisk($disk);
    $uploads = [];
    foreach (['photo.jpg', 'photo.png', 'photo.webp', 'anim.gif', 'photo.bmp', 'wrong-ext.png', 'icon.svg', 'doc.pdf'] as $original) {
        try {
            $name = rel_uploadImg(new UploadedFile($files[$original], $original, null, null, true), 'categories');
            $stored = "$diskRoot/images/categories/$name";
            $info = getimagesize($stored);
            $uploads[$original] = [
                'nameShape' => preg_replace(['/^[A-Za-z0-9]{40}/', '/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/'], ['{40}', '{uuid}'], $name),
                'storedMime' => $info['mime'], 'width' => $info[0], 'height' => $info[1],
                'bytesIdentical' => file_get_contents($stored) === file_get_contents($files[$original]),
            ];
        } catch (Throwable $e) {
            $uploads[$original] = ['exception' => (new ReflectionClass($e))->getShortName()];
        }
    }
    $resized = rel_uploadImg(new UploadedFile($files['photo.jpg'], 'photo.jpg', null, null, true), 'products/7', 'image', 15, null);
    $info = getimagesize("$diskRoot/images/products/7/$resized");
    $uploads['photo.jpg resized width=15'] = ['width' => $info[0], 'height' => $info[1]];
    $array = rel_uploadImg([new UploadedFile($files['photo.png'], 'photo.png', null, null, true), new UploadedFile($files['anim.gif'], 'anim.gif', null, null, true)], 'sliders', 'media');
    $uploads['array'] = array_map(fn ($e) => ['key' => array_key_first($e), 'nameShape' => preg_replace(['/^[A-Za-z0-9]{40}/', '/^[0-9a-f-]{36}/'], ['{40}', '{uuid}'], reset($e))], $array);
    $fileName = rel_uploadFile(new UploadedFile($files['doc.pdf'], 'Doc Name.pdf', null, null, true), 'user');
    $uploads['uploadFile'] = ['nameShape' => preg_replace('/^[0-9]{10}/', '{time}', $fileName), 'exists' => is_file("$diskRoot/files/user/$fileName")];
    $result['uploads'][$disk] = $uploads;
    $result['modes'][$disk] = modes($diskRoot);
}

foreach (['local', 'public'] as $disk) {
    foreach (['http://ewan.test', 'http://ewan.test/'] as $appUrl) {
        config(['filesystems.default' => $disk, 'app.url' => $appUrl, 'filesystems.disks.public.url' => $appUrl . '/storage']);
        Storage::forgetDisk($disk);
        app()->instance('request', Request::create('https://api.ewan.example/api/client/home'));
        app('url')->setRequest(app('request'));
        foreach (['images/categories/x.png', '/images/products/7/y.jpg'] as $path) {
            $result['urls'][] = ['disk' => $disk, 'appUrl' => $appUrl, 'path' => $path, 'url' => rel_public_storage_url($path)];
        }
    }
}

$json = json_encode($result, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES);
file_put_contents($out, str_replace("\r\n", "\n", $json) . "\n");
echo "wrote $out\n";
