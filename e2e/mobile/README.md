# Client app (Flutter) on an Android emulator — Maestro flows

Black-box flows for the client app, kept here so the Flutter repository stays untouched. They drive the installed app
through its accessibility tree (Flutter labels), against the local .NET API. Results: [`docs/qc/e2e/report.md`](../../docs/qc/e2e/report.md#client-app-android-emulator-maestro).

| Flow | Checks |
|---|---|
| `01-guest-home-and-vouchers` | Visitor: home lists the seeded categories; vouchers show coupons for everyone and **not** the coupon targeted at chosen clients (F-08, `VIP50`) |
| `02-sign-in-wrong-password` | Wrong password → stays on "Welcome Back!", no account menu |
| `03-sign-in-account-menu` | client1 (+966 510100000) signs in → My Orders / My Wallet / My Addresses |
| `04-my-orders` | Orders newest first (#95, #52), status text, an order opens: items, address |
| `05-wallet` | Balance from the API (0.00 SAR for client1), withdraw action, empty movements |
| `06-vouchers-targeted` | Signed in, client1 also sees `VIP50` (targeted at them, F-08) |

`subflows/sign-in.yaml` signs in through Profile → Sign In (country picker → Saudi Arabia, phone, password).

## Run

1. API + seed as for the browser suite ([`docs/qc/e2e/README.md`](../../docs/qc/e2e/README.md)), on port 8000.
2. Android SDK with an emulator (e.g. `pixel_6`, android-34 google_apis x86_64; `emulator -avd <name> -gpu swiftshader_indirect`).
3. The app built for the emulator: in a local Flutter checkout (branch `release`) set `BASE_URL = "http://10.0.2.2:8000/api"`
   in `lib/config/server_gate.dart` `_getBeaseUrl()` and allow cleartext in `android/app/src/debug/AndroidManifest.xml`
   (`android:usesCleartextTraffic="true"`) — local only, never committed — then `flutter build apk --debug` and
   `adb install -r build/app/outputs/flutter-apk/app-debug.apk`.
4. [Maestro](https://maestro.mobile.dev) 2.x with Java 17:
   ```bash
   cd e2e/mobile
   maestro test -e PASSWORD=<SimulationSeeder.DemoPassword> --format junit --output report.xml .
   ```
   Each flow starts the app with a cleared state, so they run in any order (about 5 minutes for all six).

**Note:** images show placeholders on the emulator — the API builds image URLs from `Laravel__AppUrl` (`127.0.0.1`, the
device itself on an emulator) and a fresh seed has no image files. Set `Laravel__AssetUrl=http://10.0.2.2:8000` to see
uploaded images.
