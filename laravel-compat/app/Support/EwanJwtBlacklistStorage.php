<?php

namespace App\Support;

use Illuminate\Contracts\Cache\Repository;
use Tymon\JWTAuth\Contracts\Providers\Storage;

/**
 * Ewan .NET migration, design D11 / §5.4 — the JWT blacklist shared by Laravel and .NET.
 *
 * Replaces tymon's Illuminate storage (config/jwt.php 'providers.storage'). Requires CACHE_DRIVER=redis.
 *  - a revocation is the cache entry "ewan:jwt:revoked:{jti}" holding 'forever' (RedisStore writes it PHP-serialized,
 *    no expiry), physical key {REDIS_PREFIX}{CACHE_PREFIX}:ewan:jwt:revoked:{jti} in the cache database;
 *  - revocations made before the switch (file cache) are honoured through the set "ewan:jwt:legacy-sha1" of
 *    sha1(jti) values written by scripts/export-jwt-blacklist.php.
 * No tags are used, so the physical keys are the same for every reader.
 */
class EwanJwtBlacklistStorage implements Storage
{
    public const REVOKED = 'ewan:jwt:revoked:';
    public const LEGACY = 'ewan:jwt:legacy-sha1';

    /** @var \Illuminate\Contracts\Cache\Repository */
    protected $cache;

    public function __construct(Repository $cache)
    {
        $this->cache = $cache;
    }

    public function add($key, $value, $minutes)
    {
        $this->cache->put(self::REVOKED . $key, $value, $minutes * 60);
    }

    public function forever($key, $value)
    {
        $this->cache->forever(self::REVOKED . $key, $value);
    }

    public function get($key)
    {
        $value = $this->cache->get(self::REVOKED . $key);
        if ($value !== null) {
            return $value;
        }

        return $this->legacyRevoked($key) ? 'forever' : null;
    }

    public function destroy($key)
    {
        return $this->cache->forget(self::REVOKED . $key);
    }

    public function flush()
    {
        $this->cache->flush();
    }

    protected function legacyRevoked($key): bool
    {
        $store = $this->cache->getStore();

        return (bool) $store->connection()->sismember($store->getPrefix() . self::LEGACY, sha1($key));
    }
}
