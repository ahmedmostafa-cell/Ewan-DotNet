# Feature Specification: Shared Storage, File Parts, Image Pipeline (S-011)
**Branch**: `011-storage-images` · **Created**: 2026-12-04 · **Input**: design §6.1 row 11, D13, D25; analysis 06 §6; rules 31–32.

## Context & ground-check
Measured in Ewan-Laravel **origin/release** (the deployed code; the working tree's helpers differ): `app/Http/helpers.php` `uploadImg` / `uploadGIFImg` / `uploadFile` / `public_storage_*`, `config/filesystems.php` (default disk = `FILESYSTEM_DRIVER`, local or public), `docker/php.ini` (upload_max_filesize 20M), Intervention Image (GD); no caller passes resize dimensions. S-006 had skipped multipart file parts. **Scope**: hybrid (extends S-006 input).

## Requirements
- FR-001 Multipart file parts → files bag exactly as PHP rfc1867 + Symfony + Laravel (bracket names, basename, empty name dropped, oversize error 1, octet-stream default, max_file_uploads, files win in `all()`, `hasFile`).
- FR-002 Content typing (finfo subset) + guessExtension + hashName (no dot without extension).
- FR-003 uploadImg: re-encode same format/dimensions under `images/{folder}/{hashName}`; GIF stored as-is as `{uuid}___{original}`; non-images fail (Laravel 500); uploadFile `files/{folder}/{time}___file_{original}`.
- FR-004 Disk rules: writes on the default disk; exists/delete helpers under `storage/app/public`; URLs local → request host `asset()`, public → `APP_URL/storage` verbatim (`//` quirk); dirs 0755 / files 0644.
- FR-005 Cross-runtime: shared `storage/app` read/write/delete both ways; .NET files served by Laravel (rollback).

## Success criteria
SC-001 parity on recorded corpora (13 multipart cases, 11 file types, uploads ×2 disks, 8 URLs). SC-002 cross-runtime run 10/10. SC-003 each rule red-demonstrated.
