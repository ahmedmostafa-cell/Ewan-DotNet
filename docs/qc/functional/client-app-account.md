# Functional Tests — Client App: Account, Auth, Settings, Addresses, Content

## Story objective

The Ewan **client mobile app** (Flutter, `D:\Ewan-Flutter\Ewan-Flutter`, branch `release`) lets a shopper browse as a
guest, create an account (phone + OTP), sign in, manage the profile, password, addresses and app settings, and read the
About / Return Policy / Terms pages and the Contact Us page. This file covers everything except shopping (see
`client-app-shopping.md`, prefix CA2) and orders / wallet / notifications (see `client-app-orders-wallet.md`, prefix CA3).

**Screens and routes** (from `lib/routes/app_routes.dart`): Splash `/splash` · Stepper (main-category picker) `/stepper_pages` ·
Login `/login` · Register `/register` · OTP `/check_code` · Forgot password `/recovery_pass` · Reset password `/reset_password` ·
Success page `/successfly_age` · Bottom bar `/nav_barw` (Home · Providers · Categories · Notifications · Profile) ·
Edit profile `/profile/update_profile` · Change password `/profile/update_password` · Settings `/profile/settings` ·
About pages `/profile/about_pages` + `/profile/about_pages/static_page` · Contact Us `/profile/contact_us` ·
My Addresses `/profile/addresses` · Add/Edit address `/profile/addresses/add_addresse` · Map pin `/profile/addresses/add_addresse/pick_location`.

**Stories covered:** S-016 (country picker), S-017 (city picker), S-019 / S-020 (static pages, contact info + form, settings-driven values),
S-026 (client auth), S-027 (client account: profile, phone, password, settings, addresses, delete account, count badges), FE-2 (deleted accounts).

> Run every row **through the app UI** on an emulator or device. Tags: `[built]` testable now · `[partial]` works but not as
> intended (actual behaviour noted, finding linked) · `[gap]` not built / not reachable (case written for when it is).
> Mark each row ✅/❌ in Result. Accounts: clients `client1@ewan.test` … `client30@ewan.test`, country Saudi Arabia (+966),
> phones `510100000` … `510100029` (client N = `5101000(N-1)` zero-padded, e.g. client1 = `510100000`, client5 = `510100004`);
> **client30 (`510100029`) is banned**. Providers `provider1@ewan.test` … (`510001000` …). All seeded accounts use the
> **demo password (see README)**. Never reset or change a seeded account's password — use a freshly registered account for those cases.

## 0. Setup (read before testing — also applies to CA2 and CA3)

| Item | What to do |
|---|---|
| Backend | Start the .NET API (`dotnet run --project src/Ewan.API/Ewan.API.csproj`, or `docker compose up -d` which publishes port **8080** by default, `API_PORT`) and seed it with `tools/Ewan.Seeder` (scale small). Note the HTTP port the API listens on. |
| Point the app at the local API | Open `D:\Ewan-Flutter\Ewan-Flutter\lib\config\server_gate.dart`, method `_getBeaseUrl()` (line ~469). The **first line of the method** assigns the base URL unconditionally: `BASE_URL = "http://10.0.2.2:8000/api";` (line 470 in the current working copy — an uncommitted local edit; the committed `release` HEAD has the Heroku staging URL there). Because `BASE_URL` is set first, the following `if (BASE_URL != null) return BASE_URL;` always returns and the **Firebase RTDB lookup (`base_url_client.json`) and the DigitalOcean fallback never run**. That one string must be `http://<host>:<api-port>/api`: on the Android emulator `<host>` = `10.0.2.2` (alias of the PC's localhost), on a physical phone the PC's LAN IP. The path must end in `/api` (no trailing slash). The working copy currently says port **8000** (the old Laravel port) — make sure the .NET API is reachable on that port or have the developer change the port in that string (testers do not edit code). |
| Cleartext HTTP | Use a **debug** build (`flutter run`). The debug `AndroidManifest.xml` (uncommitted local edit) sets `usesCleartextTraffic="true"`; a release build cannot call an `http://` API. TLS checks are disabled app-wide, so a self-signed `https://` URL would also work. |
| Device / emulator | Android emulator **with Google Play services** (a "Google APIs/Play" image) or a real phone: the app sends the Firebase push token as `device_token`, and **login/OTP verify refuse to proceed without it** (see F123). Location permission on (address map pin), camera/gallery permission (avatar, review/return photos). |
| OTP codes | SMS is off locally (setting `use_sms_service` ≠ `enable`), so every OTP is **1111** (register, login-unverified, forgot password, resend, edit number) and the phone-change code is always **1111**. |
| Tap sandbox (card payments, wallet top-up) | The app reads its Tap mode from the public Firebase RTDB value `https://ewanapp-119ff-default-rtdb.firebaseio.com/payment_mode.json`: `"sandbox"` → Tap **sandbox**; `"none"` → card session fails with an error toast; anything else → **production (real money)**. Before any card / top-up case open that URL in a browser and confirm it returns `"sandbox"`; if it does not, **skip all card/top-up cases** and report it. Use Tap's published sandbox test cards. |
| Push notifications | Only arrive if the API has the Firebase service-account credentials configured (FCM project `ewanapp-119ff`). Without them push cases (CA3) are skipped; in-app notification list cases still run. |
| Language | The app starts in English; switch in Profile > Settings > App Language. Backend messages follow the app language (sent as `Accept-Language`). |
| Known blocker | **Product details never open** on this build (F100, see CA2): the app calls `GET /api/v2/client/products/{id}`, which the .NET API does not implement. Add-to-cart is only reachable from product details, so fill a cart for testing via **My Orders > Repeat Order** on a delivered/finished order. |

## A. Launch, guest mode, stepper

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-001 | [built] First launch as guest | Fresh install (or clear app data) → launch the app | Splash shows ~4 s, then the bottom bar opens on **Home** without asking to log in; Home sections load from the server (no error widget) | ☐ |
| CA1-002 | [built] Default country cached on first launch | Fresh install → launch → open Login → look at the phone field's country prefix | Prefix shows the first country returned by the server (seeded: **+966**) — loaded once at startup | ☐ |
| CA1-003 | [built] Guest can browse all tabs | As guest tap Home, Providers, Categories, Profile | Each tab loads real data; Profile shows Wishlist, Settings, Gift & Voucher, Share The App, About Ewan, Contact Us, Rate The App — but **not** My Orders, My Reviews, My Addresses, My Wallet (hidden for guests) | ☐ |
| CA1-004 | [built] Guest Notifications tab | As guest tap the Notifications tab | An error/empty state with a **Login** button is shown (the server answers "unauthenticated"); tapping Login opens the Login screen | ☐ |
| CA1-005 | [built] Guest opens Login from Profile | As guest, Profile → tap the header (avatar/name area) | Login screen opens with "Welcome Back!", phone field (+966), password, "Forgot password?", Sign In, "Not a member? Sign Up", "Login as a visitor" | ☐ |
| CA1-006 | [built] "Login as a visitor" | On Login tap **Login as a visitor** | Returns to the bottom bar (Home) still as guest | ☐ |
| CA1-007 | [built] Logged-in relaunch skips login | Log in as client1 → close the app completely → relaunch | Splash → Home as client1 (Profile shows client1's name); no login prompt | ☐ |
| CA1-008 | [gap] Stepper main-category picker | Look for the "What are you looking for today!" main-category picker after splash / first install | **Intended:** stepper lists main categories (`client/main_category`), choosing one saves it and opens Categories. **Actual (F102):** no screen navigates to `/stepper_pages`; the picker is unreachable. Mark gap | ☐ |
| CA1-009 | [built] Exit confirmation | On Home press the Android back button | Dialog "Are you sure to exit the application" with **close** / **keep me in**; keep me in stays, close exits | ☐ |

## B. Register, OTP verify, resend, edit number

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-010 | [built] Register happy path | Guest → Login → Sign Up → Full name `Qa Tester`, Email `qa.ca1.010@ewan.test`, phone +966 `512340010`, password = a strong value (8+ chars with upper, lower, digit and one of `! @ # $ & * ~`) → **Register Now** | OTP screen "Confirmation code — An authentication code has been send to 512340010" with a 1:00 countdown | ☐ |
| CA1-011 | [built] OTP correct code logs in | Continue CA1-010 → type `1111` | Code auto-submits; success page "Your account has been successfully registered" with **Let's Shopping**; tapping it opens Home logged in (Profile shows `Qa Tester`) | ☐ |
| CA1-012 | [built] OTP wrong code | Register a new number `512340012` → on OTP type `2222` | Red error toast (server "invalid code" message); the 4 boxes are cleared; still on OTP | ☐ |
| CA1-013 | [built] OTP fewer than 4 digits | On OTP type `11` → tap **Continue** | Info toast "Incorrect verification code"; nothing sent | ☐ |
| CA1-014 | [built] Resend disabled during countdown | On OTP (fresh) look at "Didn't receive the code? Resend" | Resend is inactive while the 1:00 timer counts down | ☐ |
| CA1-015 | [built] Resend after countdown | Wait until the timer reaches 0:00 → tap **Resend** | Green toast with the server message; timer restarts; `1111` still verifies | ☐ |
| CA1-016 | [built] Edit the number during registration | Register `512340016` → on OTP tap **Edit the number** → enter `512340017` → confirm | A new OTP screen for `512340017`; `1111` verifies and logs in; the account's phone is `512340017` (Profile > Edit) | ☐ |
| CA1-017 | [built] Edit number to one already used | Register `512340018` → Edit the number → `510100000` (client1) | Error toast (number already taken); stays on OTP for `512340018` | ☐ |
| CA1-018 | [built] Required fields | Sign Up → leave everything empty → Register Now | Inline errors under each field ("The Full name is required", etc.); no request sent | ☐ |
| CA1-019 | [built] Full-name rule (boundary) | Full name `Jo` (2 letters) → Register Now; then `A1i`; then `Ali` | `Jo` and `A1i` → "incorrect Full name, try again."; `Ali` accepted (rule: first two characters letters, length ≥ 3) | ☐ |
| CA1-020 | [built] Email format | Email `qa.ca1@` → Register Now; then type Arabic letters into Email | "incorrect Email, try again."; Arabic letters cannot be typed in the email field | ☐ |
| CA1-021 | [built] Weak password rejected by the app | Password `abc12345` (no upper, no special) → Register Now | Inline "Password must contain at least 8 characters, upper case, lowercase, number and special character" | ☐ |
| CA1-022 | [built] Duplicate phone | Register with phone `510100000` (client1) and a new email | Error toast: the phone has already been taken; no OTP screen | ☐ |
| CA1-023 | [built] Duplicate email | Register with new phone `512340023` and email `client1@ewan.test` | Error toast: the email has already been taken | ☐ |
| CA1-024 | [built] Invalid phone for the country | Register with phone `12345` (+966) | Error toast that the phone number is not valid for the country; no OTP | ☐ |
| CA1-025 | [partial] Guest cart merged at verify | As guest add a product to the cart → register a new account → verify `1111` → open Cart | **Intended:** the guest's cart lines are now in the new account's cart. **Blocked (F100):** guests can only add to cart from product details, which does not open. Record blocked | ☐ |

## C. Login (phone and email)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-030 | [built] Login with phone | Login → +966 `510100000` + demo password → Sign In | Home opens as client1; cart badge shows client1's cart count | ☐ |
| CA1-031 | [built] Wrong password | +966 `510100000` + password `Wrong#Pass1` → Sign In | Red toast "These credentials do not match our registered data."; stays on Login | ☐ |
| CA1-032 | [built] Unknown phone | +966 `519999999` + any strong password | Red toast: the selected phone is invalid; stays on Login | ☐ |
| CA1-033 | [built] Banned client | +966 `510100029` (client30) + demo password | Red toast "The account is banned by admin <reason>" (Arabic: «الحساب محظور من الإدارى بسبب…»); not logged in | ☐ |
| CA1-034 | [built] Unverified account goes to OTP | Register `512340034` but close the app on the OTP screen → relaunch → Login with `512340034` + its password | The app opens the OTP screen for `512340034` (server answers "not verified" and stores a new code); `1111` logs in | ☐ |
| CA1-035 | [built] Provider account refused in the client app | +966 `510001000` (provider1) + demo password | Red toast "These credentials do not match our registered data."; not logged in | ☐ |
| CA1-036 | [built] Empty fields | Leave phone and password empty → Sign In | Inline "The Phone number is required" / "The Password is required"; no request | ☐ |
| CA1-037 | [built] Password format check before sending | +966 `510100000` + `short` → Sign In | Inline strong-password rule message (the app applies its strong rule on the login form too) | ☐ |
| CA1-038 | [partial] Login with email | Login → tap **Login with email** → `client1@ewan.test` + demo password → Sign In | **Intended:** logs in as client1. **Actual (F101):** the app sends no email (and no phone) in email mode, so the server answers a "phone is required" validation toast; email login never works. Record | ☐ |
| CA1-039 | [built] Toggle phone/email mode | Tap **Login with email**, then **Login with phone** | Field switches between Email and phone (+966 prefix); link text toggles | ☐ |
| CA1-040 | [built] Login destination | (a) As guest Profile → tap the header → log in as client1. (b) Log out, then log in from the Login screen reached through Settings/Profile again | (a) and (b): after Sign In the app clears the stack and opens Home logged in. (Logins started from a gated action — coupon Apply / Checkout — return to that screen instead; covered by CA2-081/CA2-098, blocked by F100) | ☐ |
| CA1-041 | [built] Inactive (deactivated) client | In Admin > Users deactivate `client5@ewan.test` (if the screen offers it) → in the app log in as +966 `510100004` | Red toast "The account is not activated"; not logged in. (Skip if Admin offers no deactivate control; note it.) | ☐ |

## D. Forgot / reset password

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-045 | [built] Forgot password full flow | Use the account from CA1-010 (`512340010`). Login → **Forgot password?** → phone `512340010` → **Send** → OTP `1111` → Reset Password: new strong password twice → **Reset Password** | Success page "Your Password Has Been reset Successfully!" with **Sign In**; login with the new password works, the old one gives "These credentials do not match…" | ☐ |
| CA1-046 | [built] Forgot password unknown phone | Forgot password → `519999998` → Send | Red toast: the selected phone is invalid; stays on the screen | ☐ |
| CA1-047 | [built] Reset — confirmation mismatch | Reach Reset Password (CA1-045 steps) → password `Abcdef#1`, confirm `Abcdef#2` | Inline "Passwords do not match"; nothing sent | ☐ |
| CA1-048 | [built] Reset — weak password | Reach Reset Password → `abcdef` twice | Inline strong-password rule message | ☐ |
| CA1-049 | [built] Reset OTP wrong code | Forgot password `512340010` → OTP `3333` | Red toast; boxes cleared; stays on OTP | ☐ |
| CA1-050 | [built] "Edit the number" in reset flow goes back | Forgot password → OTP → **Edit the number** | Returns to the phone entry screen (no dialog in the reset flow) | ☐ |

## E. Session: logout, deleted account (FE-2)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-055 | [built] Logout | Logged in as client2 → Profile → Settings → **Logout** → sheet "You Will Logout! are you sure?" → Logout | App returns to guest mode (Profile without My Orders); cart badge resets to the guest cart | ☐ |
| CA1-056 | [built] Logout — keep me in | Settings → Logout → **keep me in** | Sheet closes; still logged in | ☐ |
| CA1-057 | [partial] Account deleted from the dashboard while logged in (FE-2) | Register a throw-away client `512340057` and stay logged in on the device → in Admin > Users delete that client → in the app pull-to-refresh My Orders (or open Notifications) | The server now treats the token as logged out: the screen shows the error state with a **Login** button; tapping it opens Login. **Actual quirk (F105):** the app does not clear its stored user — Profile still shows the old name until you log in again or log out. Record | ☐ |
| CA1-058 | [built] Deleted account cannot log in | After CA1-057, log in with `512340057` + its password | Red toast: the selected phone is invalid | ☐ |
| CA1-059 | [built] Token revoked after logout | Log in as client3 on two emulators (A and B) → log out on A → on B nothing changes; on A log back in | B keeps working (each device has its own token); A works after re-login | ☐ |

## F. Profile: name, email, avatar, phone change

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-060 | [built] Edit profile loads current data | Log in as client4 → Profile → tap the header → Edit Your Info | Avatar, Email `client4@ewan.test`, Full name, phone +966 `510100003` (shows **Verified**) are prefilled | ☐ |
| CA1-061 | [built] Change name | Full name → `Client Four QA` → **Save Changes** | The app restarts itself; green toast "Profile updated successfully"; Profile header shows the new name; still logged in | ☐ |
| CA1-062 | [built] Save without changes | Open Edit Your Info → Save Changes immediately | Info toast "Modify the data so that you can save it"; nothing sent | ☐ |
| CA1-063 | [built] Name rule (boundary) | Full name `Q` → Save; then `Qa` | "incorrect Full name, try again." for both (min 3, first two letters) | ☐ |
| CA1-064 | [built] Change email — valid | Email → `client4.qa@ewan.test` → Save | Success; reopening Edit shows the new email; Admin > Users > client4 shows the new email | ☐ |
| CA1-065 | [built] Change email — taken | Email → `client1@ewan.test` → Save | Red toast: the email has already been taken; profile unchanged | ☐ |
| CA1-066 | [built] Change avatar from gallery | Tap the avatar → Gallery → pick a JPG/PNG → Save | Success; the new picture shows in Profile and after relaunch | ☐ |
| CA1-067 | [built] Avatar from camera | Tap avatar → Camera → take a photo → Save | Success; picture updated | ☐ |
| CA1-068 | [built] Avatar unsupported type | Tap avatar → Gallery → pick a GIF or WEBP → Save | Red toast that the avatar must be jpg/jpeg/png; old avatar kept | ☐ |
| CA1-069 | [built] Phone change requires verification | Edit the phone to a new number → tap Save Changes without tapping Verify | Info toast "Please verify new phone befor update"; nothing saved | ☐ |
| CA1-070 | [partial] Phone change — Saudi 9-digit number | Phone → `512340070` → tap **Verify** | **Intended:** "code sent" toast, timer starts, code field appears. **Actual (F104):** red toast that the phone must be between 10 and 23 digits — a 9-digit KSA number can never be verified, so KSA users cannot change their phone. Record | ☐ |
| CA1-071 | [built] Phone change — 10+ digit number | Phone → `5123400710` (10 digits) → Verify → code `1111` → Confirm → Save Changes | Green toast after Verify; after Confirm the button shows **Verified**; Save succeeds; Admin > Users shows the new phone | ☐ |
| CA1-072 | [built] Phone change — wrong code | Phone → `5123400720` → Verify → code `2222` → Confirm | Red toast (invalid code); phone not changed | ☐ |
| CA1-073 | [built] Phone change — number of another client | Phone → a phone already used by another client with 10+ digits (e.g. the one set in CA1-071) → Verify | Red toast (already used); no code sent | ☐ |

## G. Change password

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-075 | [built] Change password happy path | Use a fresh account (register `512340075`) → Edit Your Info → **Change Password** → current password, new `Newpass#75`, confirm `Newpass#75` → Save Changes | Green toast; log out and log in with `Newpass#75` works; the old password fails | ☐ |
| CA1-076 | [built] Wrong current password | Current `Wrong#Pass1`, new/confirm `Newpass#76` | Red toast that the old password is incorrect; password unchanged | ☐ |
| CA1-077 | [built] Confirm mismatch | New `Newpass#77`, confirm `Newpass#78` | Inline "Passwords do not match" | ☐ |
| CA1-078 | [partial] Special-character sets disagree | New = `Newpass~78` (special char `~`) twice → Save | **Intended:** one consistent rule. **Actual (F103):** the app accepts `~` but the server's rule only accepts `# ? ! @ $ % ^ & * -` → red toast with the server's format message. Also `Newpass%78` is blocked by the app although the server accepts it. Record | ☐ |
| CA1-079 | [built] Empty fields | Leave all three empty → Save | Inline required messages; nothing sent | ☐ |

## H. Settings: notifications, language, dark mode, delete account

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-080 | [built] Notifications toggle off/on | Logged in as client6 → Settings → **Allow Notifiactions** switch off → leave and reopen Settings → switch on | Switch state follows the server each time (off after reopen, then on); no error toast | ☐ |
| CA1-081 | [built] Notifications off stops pushes | client6 notifications off → in Provider portal change the status of one of client6's pending orders | No push arrives on the device (the in-app list still gets the entry). Turn back on → next status change pushes (requires FCM setup) | ☐ |
| CA1-082 | [built] Language English → Arabic (logged in) | Settings → **App Language** → choose العربية | App reloads in Arabic, layout flips right-to-left; Admin > Users > client6 shows locale `ar` (server-side language saved) | ☐ |
| CA1-083 | [built] Language as guest | As guest Settings → App Language → العربية | App switches to Arabic locally; no error (no server call for guests) | ☐ |
| CA1-084 | [built] Dark mode | Settings → **Dark Mode** on, then off; relaunch in between | Theme switches immediately and the choice survives a relaunch | ☐ |
| CA1-085 | [built] Delete account — cancel | Settings → **Delete My Account** → sheet "You Will delete your account! are you sure?" → **keep me in** | Nothing happens; still logged in | ☐ |
| CA1-086 | [built] Delete account — confirm | Register a throw-away `512340086` (email `qa.ca1.086@ewan.test`) → Settings → Delete My Account → **Delete** | App returns to guest mode; logging in with `512340086` gives "selected phone is invalid"; the client no longer appears in Admin > Users | ☐ |
| CA1-087 | [built] Deleted phone/email can register again | After CA1-086 register again with `512340086` and `qa.ca1.086@ewan.test` | Registration succeeds (the deleted account freed both) and OTP `1111` logs in to a **new, empty** account | ☐ |
| CA1-088 | [built] Deleted account's orders kept for admin | Delete (as in CA1-086) an account that placed an order → Admin > Orders | The order is still listed (orders are kept for accounting) | ☐ |
| CA1-089 | [built] Settings for guest | As guest open Settings | Notifications, Dark Mode, App Language visible; **Delete My Account** and **Logout** hidden | ☐ |

## I. Addresses (S-016/S-017 pickers)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-090 | [built] Address list | client7 → Profile → My Addresses | Saved addresses listed with name, details, default marker; empty account shows "You don't have any addresses added yet!" | ☐ |
| CA1-091 | [built] Add address happy path | My Addresses → Add New Address → map pin (tap "Tap to get your location", allow location, move pin, confirm) → Address name `Home QA`, Full name `Client Seven`, Country Saudi Arabia, City (pick any), Postal code `12345`, phone `512340091`, tick "Save for faster checkout next time" → **Save & Continue** | Address appears in the list with the reverse-geocoded description and is marked default | ☐ |
| CA1-092 | [built] Country picker lists live countries (S-016) | Add address → tap Country | Bottom sheet "Select your Country" lists the countries from the server (names in the app language) | ☐ |
| CA1-093 | [built] City requires country first (S-017) | Add address (no country chosen) → tap City | Info toast "Select City first"-style message asking to choose the country first; after choosing Saudi Arabia, City lists only its cities | ☐ |
| CA1-094 | [built] Required fields | Add address → Save & Continue with Full name, Country, City, phone empty | Inline required messages; nothing saved | ☐ |
| CA1-095 | [built] Full-name rule | Full name `A` → Save | "incorrect Full name, try again." | ☐ |
| CA1-096 | [built] Postal code optional and max 30 | Save with postal code empty; then edit with a 31-digit postal code | Empty → saved; 31 digits → red toast "may not be greater than 30 characters" | ☐ |
| CA1-097 | [built] Invalid phone for the country | Phone `123` → Save | Red toast: the phone number is not valid for the country | ☐ |
| CA1-098 | [built] Edit address | Tap **Edit** on `Home QA` → change Address name to `Home QA 2`, move the pin → Save | List shows the new name and description | ☐ |
| CA1-099 | [built] Make another address default | Have two addresses → tap the default marker on the non-default one | That one becomes default, the other loses the marker; Cart > Checkout pre-selects it; Home/count badge default address updates | ☐ |
| CA1-100 | [built] Delete address — confirm and cancel | Delete on `Home QA 2` → sheet "You Will delete this address! are you sure?" → Cancel; then Delete → **Delete the address** | Cancel keeps it; confirm removes it from the list | ☐ |
| CA1-101 | [built] Delete an address used by a past order | Delete the address used by one of client7's orders → open that order | Delete succeeds; the order still shows its address details (snapshot kept) | ☐ |
| CA1-102 | [built] Map pin default and GPS off | Turn device location off → Add address → open the map | The map opens at the default centre; pin can be placed by tapping; turning location on and tapping "my location" recentres | ☐ |

## J. About, Return Policy, Terms, Contact Us (S-019/S-020)

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-105 | [built] About pages menu | Profile → About Ewan | Three entries: About Us, Return Policy, Terms & Conditions | ☐ |
| CA1-106 | [built] About Us content | About Ewan → About Us | Blocks entered in Admin > About (title, HTML description, image) in ordering order; images load | ☐ |
| CA1-107 | [built] Terms content | About Ewan → Terms & Conditions | Admin's Terms blocks shown | ☐ |
| CA1-108 | [built] Return Policy (privacy) content | About Ewan → Return Policy | Admin's Privacy/Policy blocks shown | ☐ |
| CA1-109 | [built] Content follows language | Switch to Arabic → open About Us | Arabic title/description from the Arabic translation of each block | ☐ |
| CA1-110 | [built] Admin edit reflects in app | Admin > About: edit a block title to `About QA` → app: reopen About Us | New title shown | ☐ |
| CA1-111 | [built] Contact info | Profile → Contact Us | Our Location map (hidden when the admin's lat/lng are 0), phone, email, WhatsApp, store links; "Follow US" icons only for social links that start with `http` (values from Admin > Settings) | ☐ |
| CA1-112 | [built] Contact info follows settings | Admin > Settings: change the contact email to `support.qa@ewan.test` → app: reopen Contact Us | New email shown | ☐ |
| CA1-113 | [built] Contact form happy path | Contact Us → Full name `Qa Contact`, Email `qa.contact@ewan.test`, Phone `0512340113` (10 digits with leading 0), How can we help? `Testing the contact form` → **Send Message** | Green toast with the server message; the message appears in Admin > Contacts (if that screen exists) | ☐ |
| CA1-114 | [partial] Contact form with a 9-digit phone | Same as CA1-113 but Phone `512340114` | **Actual (F104):** red toast that the phone must be between 10 and 23 digits (a normal KSA mobile without leading 0 is refused). Record | ☐ |
| CA1-115 | [built] Contact form validation | Leave Full name empty → Send; then Full name `Q`; then Email `bad@` | "The Full name is required"; "incorrect Full name, try again."; "incorrect Email, try again." | ☐ |
| CA1-116 | [built] Contact message boundary | Message `a` (1 char) → Send; then 2 chars `ok` | 1 char → red toast (at least 2 characters); 2 chars → success | ☐ |
| CA1-117 | [built] Contact as guest | As guest send a valid contact message | Success (guests may contact) | ☐ |

## K. Profile menu, share/rate, count badges

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-120 | [built] Cart badge — logged in | client1 has N cart lines (fill via Repeat Order) → look at the cart icon on Home / Profile app bar | Badge shows N; after deleting a line it decreases; empty cart → no badge | ☐ |
| CA1-121 | [partial] Cart badge — guest | As guest with a guest cart line (only once F100 is fixed) → look at the cart icon | **Intended:** guest's count. **Actual (F124):** the app sends the guest token only when logged in (inverted), so a guest's badge stays 0. Record | ☐ |
| CA1-122 | [gap] Unread notifications badge | Have unread notifications → look at the Notifications tab | **Intended:** an unread badge (`notifications/unread_notifications_count`, or `count_of_notification`). **Actual (F112):** the app shows no notification badge. Mark gap | ☐ |
| CA1-123 | [built] Share the app | Profile → Share The App | System share sheet opens with "You can download Ewan app through the following links: IOS … Android …" | ☐ |
| CA1-124 | [built] Rate the app | Profile → Rate The App | Opens the store page (Play Store on Android) | ☐ |

## L. Access by account type

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-125 | [built] Guest cannot reach account-only menus | As guest look at Profile | My Orders, My Reviews, My Addresses, My Wallet are not shown; tapping the header opens Login | ☐ |
| CA1-126 | [built] Banned client blocked | See CA1-033; additionally ban `client29@ewan.test` (+966 `510100028`) in Admin > Users while logged in on the device → refresh My Orders | Login refused for banned accounts; an already logged-in account keeps its token (ban is enforced at login). Record what happens on refresh | ☐ |
| CA1-127 | [built] Staff account refused | Log in with staff phone +966 `510000001` (superadmin) + demo password | "These credentials do not match our registered data." | ☐ |

## M. Language / RTL

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-130 | [built] Arabic labels and RTL on auth screens | Switch to Arabic → log out → open Login, Register, Forgot password, OTP | All labels Arabic («تسجيل الدخول», «تسجيل الدخول كزائر»…), layout right-to-left; phone field stays left-to-right with +966 | ☐ |
| CA1-131 | [built] Server messages in Arabic | In Arabic try a wrong password (CA1-031) and a banned login (CA1-033) | Toasts in Arabic («بيانات الإعتماد هذه غير متطابقة مع البيانات المسجلة لدينا.», «الحساب محظور من الإدارى بسبب…») | ☐ |
| CA1-132 | [built] App validation messages in Arabic | In Arabic submit Register with a weak password and mismatched reset confirmation | «يجب أن تحتوي كلمة المرور على 8 أحرف…», «كلمة المرور غير مطابقة» | ☐ |
| CA1-133 | [built] Settings and Addresses in Arabic | In Arabic open Settings, My Addresses, Add address, Contact Us | All labels Arabic, RTL; country/city names Arabic | ☐ |

## Integration with other screens

| # | Test name | Steps (what you do) | Expected (what you should see) | Result |
|---|---|---|---|---|
| CA1-140 | [built] New app registration appears in Admin | Register `512340140` in the app → Admin > Users (superadmin) | The new client is listed with the name, email, phone and country used | ☐ |
| CA1-141 | [built] Admin ban takes effect in the app | Admin > Users → ban `client28@ewan.test` with reason `QA ban` → app: log in as +966 `510100027` | "The account is banned by admin QA ban" | ☐ |
| CA1-142 | [built] Admin unban | Unban client28 in Admin → app login | Login succeeds | ☐ |
| CA1-143 | [built] Admin-deleted account logged out (FE-2) | See CA1-057 | Next request shows the Login state | ☐ |
| CA1-144 | [built] Country disabled/removed in Admin | Admin > Countries: (on a test country only) delete an unused country → app: Add address → Country picker | The deleted country no longer appears; a country in use cannot be deleted in Admin (error toast, FE-3) and still appears in the app | ☐ |
| CA1-145 | [built] City shipping flag in Admin vs address | Admin > Cities: create city `QA City` under Saudi Arabia → app: Add address → City picker | `QA City` is listed under Saudi Arabia | ☐ |
| CA1-146 | [built] Profile change visible to Admin | Change name in app (CA1-061) → Admin > Users > client4 | Admin shows the new name | ☐ |

## Gaps / partials

| # | Test name | Steps (what you do) | Expected vs. actual | Result |
|---|---|---|---|---|
| CA1-150 | [gap] Social login | Look for Google/Apple/Facebook buttons on Login | **Intended (S-026 route):** social sign-in. **Actual (F121):** buttons are commented out in the app and `client/social-login` is not implemented in .NET. Mark gap | ☐ |
| CA1-151 | [gap] Device token refresh at startup | Log in, then let the FCM token rotate (reinstall Google Play services data) → relaunch | **Intended:** the app posts the new token to `contributor/fcm_update`. **Actual (F122):** route not implemented in .NET (404, ignored by the app); pushes reach the device only with the token captured at the last login/verify. Mark gap | ☐ |

## Known limitations (findings)

| ID | Severity | Type | Side | Description | Cases |
|---|---|---|---|---|---|
| F101 | Medium | Bug | FE | Email login sends neither `email` nor `phone` (the backend reads the identifier from `phone`), so login with email always fails with a "phone is required" message. Same in Laravel. | CA1-038 |
| F102 | Low | Missing feature (gap) | FE | Stepper / main-category picker (`/stepper_pages`) is registered but never navigated to. | CA1-008 |
| F103 | Low | Design-convention | both | Password rules disagree: app = 8+ with upper/lower/digit/one of `!@#$&*~` (register, login, reset, change); server register/reset = min 6, change-password = 8+ with one of `#?!@$%^&*-`. `~` passes the app but fails change-password; `% ^ ? -` pass the server but are blocked by the app. | CA1-021, CA1-078 |
| F104 | Medium | Bug | BE | Phone change (`add_phone`/`verify_phone`) and the contact form require 10–23 digits, so normal 9-digit Saudi mobiles are refused (phone change impossible for KSA numbers). Laravel parity. | CA1-070, CA1-114 |
| F105 | Low | Design-convention | FE | On 401 (deleted account, revoked token) the app shows a Login button but keeps its stored user/token; it does not log out automatically. | CA1-057 |
| F112 | Low | Missing feature (gap) | FE | No unread-notifications badge and no "delete all notifications" action, although the API has `unread_notifications_count` and `delete_all_notifications`. | CA1-122, CA3 |
| F121 | Low | Missing feature (gap) | both | Social login: UI commented out; `client/social-login` not implemented in .NET. | CA1-150 |
| F122 | Low | Missing feature (gap) | BE | `POST contributor/fcm_update` not implemented in .NET (FN-2); silent 404, device token only refreshed at login/verify. | CA1-151 |
| F123 | Low | Design-convention | both | Login and first OTP verify require a `device_token`; on an emulator without Google Play services the FCM token is empty, the app drops the field and the server answers "device token is required". Use a Play-enabled emulator. | Setup |
| F124 | Low | Bug | FE | `count_of_values` sends `guest_token` only when logged in (inverted), so a guest's cart badge is always 0. | CA1-121 |

## Traceability

| Feature / endpoint (METHOD path) | Story | Case IDs | Status |
|---|---|---|---|
| GET /api/client/countries | S-016 | CA1-002, CA1-092, CA1-144 | COVERED |
| GET /api/client/all_cities | S-017 | CA2 (providers city filter) | COVERED (in CA2) |
| GET /api/client/country/{country_id}/cities | S-017 | CA1-093, CA1-145 | COVERED |
| GET /api/client/main_category | S-039 | CA1-008 | GAP (no live UI — F102) |
| POST /api/client/register | S-026 | CA1-010, CA1-018…024, CA1-087 | COVERED |
| POST /api/client/verify | S-026 | CA1-011, CA1-012, CA1-025, CA1-034 | COVERED |
| POST /api/client/resend_code | S-026 | CA1-014, CA1-015 | COVERED |
| POST /api/client/edit_number | S-026 | CA1-016, CA1-017 | COVERED |
| POST /api/client/login | S-026 | CA1-030…041, CA1-127 | COVERED (email mode PARTIAL — F101) |
| POST /api/client/forgot_password | S-026 | CA1-045, CA1-046 | COVERED |
| POST /api/client/check_code | S-026 | CA1-045, CA1-049 | COVERED |
| POST /api/client/reset_password | S-026 | CA1-045, CA1-047, CA1-048 | COVERED |
| POST /api/client/logout | S-026 | CA1-055, CA1-059 | COVERED |
| POST /api/client/social-login | S-026 | CA1-150 | GAP (not in .NET, no UI) |
| POST /api/contributor/fcm_update | S-026 | CA1-151 | GAP (not in .NET — FN-2) |
| GET /api/client/profile | S-027 | — | GAP (no live UI calls it; the app uses the stored user) |
| POST /api/client/profile | S-027 | CA1-061…068 | COVERED |
| POST /api/client/add_phone | S-027 | CA1-070…073 | PARTIAL (F104) |
| POST /api/client/verify_phone | S-027 | CA1-071, CA1-072 | COVERED |
| POST /api/client/edit_password | S-027 | CA1-075…079 | COVERED |
| POST /api/client/is_allow_notification | S-027 | CA1-080, CA1-081 | COVERED |
| POST /api/client/update_lang | S-027 | CA1-082 | COVERED |
| DELETE /api/client/delete_my_account | S-027 | CA1-085…088 | COVERED |
| GET /api/client/count_of_values | S-027 | CA1-120, CA1-121 | PARTIAL (guest — F124) |
| GET /api/client/addresses | S-027 | CA1-090 | COVERED |
| POST /api/client/addresses | S-027 | CA1-091…097 | COVERED |
| PUT /api/client/addresses/{address} (app: POST + `_method=put`) | S-027 | CA1-098 | COVERED |
| GET /api/client/addresses/{address} | S-027 | — | GAP (no live UI) |
| DELETE /api/client/addresses/{address} | S-027 | CA1-100, CA1-101 | COVERED |
| POST /api/client/addresses/{address_id}/is_default | S-027 | CA1-099 | COVERED |
| GET /api/client/about | S-019/S-020 | CA1-106, CA1-109, CA1-110 | COVERED |
| GET /api/client/terms | S-019/S-020 | CA1-107 | COVERED |
| GET /api/client/policy | S-019/S-020 | CA1-108 | COVERED |
| GET /api/client/contact | S-020 | CA1-111, CA1-112 | COVERED |
| POST /api/client/contact | S-020 | CA1-113…117 | PARTIAL (F104) |
| GET /api/client/return_policy | S-020 | — | GAP (no live UI; product details shows `return_policy` from the product payload) |
| 401 for deleted accounts (FE-2) | S-027 / R-04 | CA1-057, CA1-058, CA1-143 | COVERED |
