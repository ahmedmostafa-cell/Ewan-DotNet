<?php

// Ewan .NET migration, design §8 / D26 — goes to Ewan-Laravel config/trustedproxy.php (new file).
// fideloper/proxy reads 'trustedproxy.proxies' when App\Http\Middleware\TrustProxies::$proxies is empty (as in Ewan).
// Unset TRUSTED_PROXIES keeps today's behaviour (no proxy trusted: $request->ip() = REMOTE_ADDR). Set it to the
// gateway hop(s) — the same value as the .NET setting Laravel:TrustedProxies — so both runtimes resolve the same
// client IP for the shared rate limiter. Accepts '*' (trust the immediate caller) or a comma list of IPs/CIDRs.
return [
    'proxies' => env('TRUSTED_PROXIES'),
];
