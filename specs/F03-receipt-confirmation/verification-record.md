# Verification record: F-03 receipt confirmation

| Check | Command / source | Result |
|---|---|---|
| Build | `dotnet build Ewan.sln` | 0 errors |
| F03 facts | `--filter-trait Category=F03` (integration) | 4/4 green |
| Affected suites | F01 F02 F03 S043 S044 S045 S046 S047 S048 S051 Q04 Q06 | 56/57 first: S-045 `Delivery_posts_the_vendor_earnings_once_and_marks_the_order_paid` pinned the client-only timeline that decision 6 replaces (deep review #7) → updated; S045 + F03 9/9 |
| Unit project | whole project | 1595/1595 (catalog test: 11 additions) |
| Red demos | `evidence/red/R1..R5` | all red; sources restored, rebuilt clean |
| Goldens | `deltas/F-03.json` (137: resource keys on S-043/044/045/046/047/048/051, timeline on S-045), collected with a temporary uncommitted dump loop | scoped order-story replay 7/7; full contract replay **115/115** |
| Format | `dotnet format Ewan.sln --verify-no-changes` | clean before push |
| Full suite + coverage gate | CI `build-test` | PR #71 run 48504974498 **green** (merged e167a79) |
