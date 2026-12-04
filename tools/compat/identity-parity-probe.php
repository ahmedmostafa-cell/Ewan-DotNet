<?php
// S-009: records Laravel's identity primitives with the golden-recording test secret (never a real one):
//  - tokens minted by JWTAuth::fromUser (claims, order, bytes) and by the lcobucci provider for fixed payloads
//  - validation outcomes of crafted tokens (signature, alg, required claims, iat/nbf/exp, prv, malformed)
//  - the token parser chain (Authorization header quirks, ?token=, input token)
//  - bcrypt: crypt() with fixed salts, Hash::check outcomes, Hash::make format
// Usage: php -d xdebug.mode=off tools/compat/identity-parity-probe.php <laravel-root> <out.json>
[$script, $laravel, $out] = $argv;
// The test secret must win over the Laravel checkout's .env (Dotenv never overrides existing variables); the probe
// refuses to write anything signed with another key (see the guard before file_put_contents).
const TEST_SECRET = 'golden-recording-only-jwt-secret-0123456789abcdef';
putenv('JWT_SECRET=' . TEST_SECRET);
$_ENV['JWT_SECRET'] = $_SERVER['JWT_SECRET'] = TEST_SECRET;
require $laravel . '/vendor/autoload.php';
$app = require $laravel . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();

use App\Models\User;
use Carbon\Carbon;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Hash;
use Tymon\JWTAuth\Facades\JWTAuth;

const SECRET = TEST_SECRET;
config(['jwt.secret' => SECRET, 'cache.default' => 'array']);
if (config('jwt.secret') !== SECRET) { fwrite(STDERR, "refusing: jwt.secret is not the test secret
"); exit(1); }
$now = 1764851400; // 2026-12-04 12:30:00 UTC
Carbon::setTestNow(Carbon::createFromTimestamp($now));

function b64url(string $s): string { return rtrim(strtr(base64_encode($s), '+/', '-_'), '='); }
function craft(array $header, array $claims, string $key = SECRET, string $algo = 'sha256'): string {
    $h = b64url(json_encode($header));
    $p = b64url(json_encode($claims, JSON_UNESCAPED_SLASHES));
    return "$h.$p." . b64url(hash_hmac($algo, "$h.$p", $key, true));
}
function useRequest(Request $request): void {
    app()->instance('request', $request);
    JWTAuth::setRequest($request);
    JWTAuth::parser()->setRequest($request);
}

$result = ['php' => PHP_VERSION, 'laravel' => app()->version(), 'now' => $now, 'secret' => SECRET];

// 1. minted tokens: iss = request URL (no query), sub from getJWTIdentifier()
foreach (['http://ewan.test/api/client/login', 'http://ewan.test/api/v2/provider/login?x=1', 'https://api.ewan.example/api/dashboard/login'] as $i => $url) {
    useRequest(Request::create($url, 'POST'));
    $user = new User();
    $user->forceFill(['id' => [5, 123456, 1][$i]]);
    $token = JWTAuth::fromUser($user);
    [$h, $p] = explode('.', $token);
    $result['minted'][] = ['url' => $url, 'userId' => $user->id, 'token' => $token,
        'header' => base64_decode(strtr($h, '-_', '+/')), 'payload' => base64_decode(strtr($p, '-_', '+/'))];
}

// 2. provider encoding of fixed payloads (as tymon passes them)
$provider = app('tymon.jwt.provider.jwt');
$payloads = [
    ['iss' => 'http://ewan.test/api/client/login', 'iat' => $now, 'nbf' => $now, 'jti' => 'AbCdEfGhIjKlMnOp', 'sub' => '5', 'prv' => sha1('App\Models\User')],
    ['iss' => 'http://ewan.test/api/client/verify', 'iat' => $now, 'exp' => $now + 60, 'nbf' => $now, 'jti' => 'zzzzzzzzzzzzzzzz', 'sub' => '42', 'prv' => sha1('App\Models\User')],
    ['iss' => 'http://ewan.test/api/عربي/x', 'iat' => $now, 'nbf' => $now, 'jti' => 'A/B+C=D', 'sub' => '7', 'prv' => sha1('App\Models\User')],
];
foreach ($payloads as $payload) {
    $result['encoded'][] = ['claims' => $payload, 'token' => $provider->encode($payload)];
}

// 3. validation outcomes (getPayload = decode + claim validation + blacklist; prvOk = checkSubjectModel(User))
$good = ['iss' => 'http://ewan.test/api/client/login', 'iat' => $now, 'nbf' => $now, 'jti' => 'AbCdEfGhIjKlMnOp', 'sub' => '5', 'prv' => sha1('App\Models\User')];
$hs = ['typ' => 'JWT', 'alg' => 'HS256'];
$cases = [
    'valid' => craft($hs, $good),
    'valid-past' => craft($hs, array_replace($good, ['iat' => $now - 86400 * 400, 'nbf' => $now - 86400 * 400])),
    'valid-no-prv' => craft($hs, array_diff_key($good, ['prv' => 1])),
    'valid-int-sub' => craft($hs, array_replace($good, ['sub' => 5])),
    'valid-extra-claim' => craft($hs, $good + ['role' => 'admin']),
    'valid-exp-future' => craft($hs, $good + ['exp' => $now + 10]),
    'expired' => craft($hs, $good + ['exp' => $now - 1]),
    'expired-now' => craft($hs, $good + ['exp' => $now]),
    'wrong-prv' => craft($hs, array_replace($good, ['prv' => sha1('App\Models\Admin')])),
    'iat-future' => craft($hs, array_replace($good, ['iat' => $now + 1])),
    'nbf-future' => craft($hs, array_replace($good, ['nbf' => $now + 1])),
    'iat-string' => craft($hs, array_replace($good, ['iat' => 'yesterday'])),
    'missing-iss' => craft($hs, array_diff_key($good, ['iss' => 1])),
    'missing-iat' => craft($hs, array_diff_key($good, ['iat' => 1])),
    'missing-nbf' => craft($hs, array_diff_key($good, ['nbf' => 1])),
    'missing-jti' => craft($hs, array_diff_key($good, ['jti' => 1])),
    'missing-sub' => craft($hs, array_diff_key($good, ['sub' => 1])),
    'wrong-secret' => craft($hs, $good, 'another-secret'),
    'alg-hs512' => craft(['typ' => 'JWT', 'alg' => 'HS512'], $good, SECRET, 'sha512'),
    'alg-none' => b64url(json_encode(['typ' => 'JWT', 'alg' => 'none'])) . '.' . b64url(json_encode($good)) . '.',
    'no-typ' => craft(['alg' => 'HS256'], $good),
    'tampered' => (function () use ($hs, $good) { $t = explode('.', craft($hs, $good)); $t[1] = b64url(json_encode(array_replace($good, ['sub' => '6']))); return implode('.', $t); })(),
    'two-parts' => 'abc.def',
    'garbage' => 'not-a-token',
    'bad-base64' => '!!!.@@@.###',
    'bad-json' => b64url('{nope') . '.' . b64url('{"sub":"5"}') . '.' . b64url('x'),
    'padded-base64' => (function () use ($hs, $good) { $t = explode('.', craft($hs, $good)); return $t[0] . '.' . $t[1] . '=.' . $t[2]; })(),
];
foreach ($cases as $name => $token) {
    // A request decodes once on a fresh payload factory; the singleton keeps claims between decodes otherwise.
    app('tymon.jwt.payload.factory')->emptyClaims();
    useRequest(Request::create('http://ewan.test/api/client/profile', 'GET'));
    try {
        $payload = JWTAuth::setToken($token)->getPayload();
        $outcome = ['ok' => true, 'sub' => $payload->get('sub'), 'jti' => $payload->get('jti'), 'prvOk' => JWTAuth::checkSubjectModel(User::class)];
    } catch (Throwable $e) {
        $outcome = ['ok' => false, 'error' => (new ReflectionClass($e))->getShortName(), 'jwtException' => $e instanceof Tymon\JWTAuth\Exceptions\JWTException];
    }
    $result['validation'][] = ['name' => $name, 'token' => $token] + $outcome;
}

// 4. parser chain: Authorization header, then ?token=, then input('token')
$parse = [
    ['header' => 'Bearer abc'], ['header' => 'bearer abc'], ['header' => 'BEARER   abc  '], ['header' => 'Bearer abc, Basic xyz'],
    ['header' => 'Basic xyz, Bearer abc'], ['header' => 'Bearer one Bearer two'], ['header' => 'Token abc'], ['header' => 'Bearer '],
    ['header' => 'xbearerabc'], ['header' => 'Bearer a b'], ['header' => 'Bearer abc', 'query' => 'q'], ['query' => 'q', 'body' => 'b'],
    ['body' => 'b'], ['json' => 'j'], ['header' => 'Bearer ', 'query' => 'q'], ['header' => 'Token abc', 'body' => 'b'], ['query' => ''], [],
];
foreach ($parse as $case) {
    $query = isset($case['query']) ? ['token' => $case['query']] : [];
    $server = isset($case['header']) ? ['HTTP_AUTHORIZATION' => $case['header']] : [];
    if (isset($case['json'])) {
        $request = Request::create('http://ewan.test/api/x?' . http_build_query($query), 'POST', [], [], [], $server + ['CONTENT_TYPE' => 'application/json'], json_encode(['token' => $case['json']]));
    } else {
        $request = Request::create('http://ewan.test/api/x?' . http_build_query($query), 'POST', isset($case['body']) ? ['token' => $case['body']] : [], [], [], $server);
    }
    useRequest($request);
    $result['parser'][] = $case + ['token' => JWTAuth::parser()->parseToken()];
}

// 5. bcrypt: crypt() with fixed salts (Hash::make = password_hash bcrypt cost 10 = same algorithm, random salt)
$salt = 'abcdefghijklmnopqrstuv';
$passwords = ['secret', 'Seed-Only-Pass1', 'كلمة-سر-١٢٣', str_repeat('a', 72), str_repeat('a', 72) . 'TAIL', 'p@ss w0rd!'];
foreach ($passwords as $pw) {
    $result['bcrypt'][] = ['plaintext' => $pw, 'salt' => '$2y$10$' . $salt, 'hash' => crypt($pw, '$2y$10$' . $salt)];
}
$made = Hash::make('Seed-Only-Pass1');
$result['hashMakePrefix'] = substr($made, 0, 7);
$result['hashMakeLength'] = strlen($made);
$checks = [
    ['secret', crypt('secret', '$2y$10$' . $salt)], ['wrong', crypt('secret', '$2y$10$' . $salt)],
    ['secret', crypt('secret', '$2a$10$' . $salt)], ['secret', crypt('secret', '$2b$10$' . $salt)],
    ['secret', crypt('secret', '$2y$04$' . $salt)], ['secret', ''], ['secret', 'plain-text-not-a-hash'],
    [str_repeat('a', 72) . 'DIFFERENT', crypt(str_repeat('a', 72) . 'TAIL', '$2y$10$' . $salt)],
    ['secret', '$2y$10$short'], ['secret', '$2y$03$' . substr(crypt('secret', '$2y$10$' . $salt), 7)],
    ['secret', '$2x$10$' . substr(crypt('secret', '$2y$10$' . $salt), 7)], ['secret', '$1$md5salt$abcdefghijklmnopqrstuv'],
];
foreach ($checks as [$pw, $hash]) {
    $result['hashCheck'][] = ['plaintext' => $pw, 'hash' => $hash, 'ok' => Hash::check($pw, $hash)];
}

// Safety guard: every recorded token must be signed with the test secret, or nothing is written.
$signedWithTest = function (string $token): bool {
    $parts = explode('.', $token);
    return count($parts) === 3 && hash_equals(b64url(hash_hmac('sha256', $parts[0] . '.' . $parts[1], SECRET, true)), $parts[2]);
};
foreach (array_merge(array_column($result['minted'], 'token'), array_column($result['encoded'], 'token')) as $token) {
    if (! $signedWithTest($token)) { fwrite(STDERR, "refusing: a recorded token is not signed with the test secret
"); exit(1); }
}
$json = json_encode($result, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRETTY_PRINT);
file_put_contents($out, str_replace("\r\n", "\n", $json) . "\n");
echo "wrote $out\n";
