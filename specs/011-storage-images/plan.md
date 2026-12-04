# Plan: S-011
## Clarifications (loop-answered)
- Q: Image library? → A: SkiaSharp (MIT) + Linux NoDependencies natives — no licence cost (ImageSharp's split licence has a revenue clause; Magick.NET is heavy). Bytes differ from GD by nature; format, dimensions and re-encoding (metadata stripped) are the contract (D13).
- Q: How is PHP's multipart parsing measured? → A: a real `php -S` server running Ewan-Laravel's request capture (tools/compat/multipart-probe), limits shrunk to exercise the same rules.
- Q: Which helpers are authoritative? → A: origin/release (deployed); the probe loads them from `git show origin/release:app/Http/helpers.php`.
## Accepted / deferred
- **Production FILESYSTEM_DRIVER must be `public` (or `s3`)**: with `local`, release Laravel writes to storage/app/images while URLs point at storage/app/public — uploads would be unreachable. S-015 confirms; `s3` would invalidate D25's shared-volume premise (escalation) — design S-015 row updated. `LocalPublicDisk` refuses `s3` at startup.
- Resize to other dimensions is not ported (no Ewan caller passes width/height).
- Final process user/ownership on the volume (www-data) — S-013 combined image.
- finfo is ported for the formats Ewan receives; new formats extend the probe.
## Structure
API Compat/Input: `RequestInputReader.BodyAndFilesAsync` (+`UploadLimits`), `LaravelInput.Files/HasFile`, `PhpFormParser.ParseValues`; Application/Storage `{UploadedFileContent, LaravelFileTypes, LaravelUploads (+IPublicDisk, IImageReencoder)}`; Infrastructure/Storage `{LocalPublicDisk (+LaravelStorageOptions), SkiaImageReencoder}`; probes `tools/compat/{storage-parity-probe.php, multipart-probe/}`; recorder `--storage-protocol`.
