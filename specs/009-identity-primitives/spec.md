# Feature Specification: Identity Primitives (S-009)
**Branch**: `009-identity-primitives` · **Created**: 2026-12-04 · **Input**: design §6.1 row 9, D10, D11, D27, §5.4, §8; analysis 06 §1, 10 §7 rules 23–25.

## Context & ground-check
Measured in Ewan-Laravel: tymon/jwt-auth `dev-develop` + lcobucci/jwt 4.0.4 (`config/jwt.php`: HS256, ttl null, lock_subject, blacklist on, grace 0), parser chain AuthHeaders → QueryString → InputSource, `JWTGuard::user()/login/logout`, blacklist in the file cache (`Blacklist::addForever`), `config/hashing.php` bcrypt rounds 10, predis Redis client with default prefixes. **Live routes use only `auth:api`** — the user-type middlewares are dead (analysis 06 §1.4), so no type guard is ported; `guest_token` is a plain input field consumed by S-014/S-026. **Scope**: greenfield + allowed Laravel patch (§8).

## Requirements
- FR-001 Tokens byte-identical to tymon/lcobucci for the same claims; minted claims iss (request URL)/iat/nbf/jti/sub/prv.
- FR-002 Validation as tymon: signature + alg HS256, numeric date claims, exp not past (== now valid), iat/nbf not future, sub required, missing iss/iat/nbf tolerated, missing jti never revocable, prv mismatch → guest.
- FR-003 Token from the last `bearer` in Authorization (cut at comma, trimmed), else `?token=`, else input `token`; PHP-falsy values skipped.
- FR-004 bcrypt: verify every revision/cost as password_verify (malformed → false); write `$2y$10$`.
- FR-005 Shared revocation (D11/§5.4): `…ewan:jwt:revoked:{jti}` = `s:7:"forever";`, legacy `sha1(jti)` set; Laravel compat storage + export script; container-replacement evidence.
- FR-006 Guard: optional user (guest on any failure), auth:api → 401, login mints token + sets user, logout revokes.

## Success criteria
SC-001 recorded parity (tokens, validation, parser, bcrypt) exact. SC-002 container-replacement run 16/16 against Laravel origin/release. SC-003 every rule red-demonstrated.
