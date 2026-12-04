import json, sys, collections

routes = json.load(open(sys.argv[1], encoding="utf-8"))
out = sys.argv[2]

# controller (relative to App\Http\Controllers, with "\" as "/") -> story
CTRL = {
    "Api/Dashboard/Country/CountryController": "S-016",
    "Api/Client/Help/CountryController": "S-016",
    "Api/Provider/Help/CountryController": "S-016",
    "Api/Dashboard/City/CityController": "S-017",
    "Api/Client/Help/CityController": "S-017",
    "Api/Provider/Help/CityController": "S-017",
    "Api/Dashboard/District/DistrictController": "S-018",
    "Api/Provider/Help/DistrictController": "S-018",
    "Api/Dashboard/About/AboutController": "S-019",
    "Api/Dashboard/Term/TermController": "S-019",
    "Api/Dashboard/Privacy/PrivacyController": "S-019",
    "Api/Dashboard/Setting/SettingController": "S-020",
    "Api/Client/Help/SettingController": "S-020",
    "Api/Provider/Help/SettingController": "S-020",
    "Api/Dashboard/Slider/SliderController": "S-021",
    "Api/V2/Dashboard/Slider/SliderController": "S-021",
    "Api/Dashboard/Category/CategoryController": "S-022",
    "Api/Client/Help/CategoryController": "S-022",
    "Api/Provider/Help/CategoryController": "S-022",
    "Api/Dashboard/Color/ColorController": "S-023",
    "Api/Dashboard/Size/SizeController": "S-023",
    "Api/Dashboard/Feature/FeatureController": "S-024",
    "Api/Dashboard/RateTitle/RateTitleController": "S-025",
    "Api/Dashboard/RejectReason/RejectReasonController": "S-025",
    "Api/Client/Auth/AuthController": "S-026",
    "Api/Client/User/UserController": "S-027",
    "Api/Client/Address/AddressController": "S-027",
    "Api/Provider/Auth/AuthController": "S-028",
    "Api/Provider/User/UserController": "S-029",
    "Api/Dashboard/Auth/AuthController": "S-030",
    "Api/Dashboard/Profile/ProfileController": "S-030",
    "Api/Dashboard/Manager/ManagerController": "S-030",
    "Api/Dashboard/User/UserController": "S-030",
    "Api/Dashboard/Role/RoleController": "S-031",
    "Api/Dashboard/Permission/PermissionController": "S-031",
    "Api/Dashboard/Permission/PermissionCategoryController": "S-032",
    "Api/Dashboard/Permission/PermissionLabelController": "S-032",
    "Api/Dashboard/Client/ClientController": "S-033",
    "Api/Dashboard/Provider/ProviderController": "S-033",
    "Api/Provider/Product/ProductController": "S-034",
    "Api/Provider/Help/ProductController": "S-034",
    "Api/Provider/Category/CategoryController": "S-034",
    "Api/Provider/Filter/FilterController": "S-034",
    "Api/Provider/Product/OwnProductsController": "S-035",
    "Api/V2/Provider/Product/OwnProductsController": "S-035",
    "Api/Dashboard/Product/ProductController": "S-036",
    "Api/V2/Dashboard/Product/ProductController": "S-037",
    "Api/V2/Dashboard/Product/ProductVerificationController": "S-038",
    "Api/Client/Home/HomeController": "S-039",
    "Api/Client/Product/ProductController": "S-039",
    "Api/Client/Filter/FilterController": "S-039",
    "Api/Client/Favourite/FavouriteController": "S-040",
    "Api/V2/Client/Favourite/FavouriteController": "S-040",
    "Api/Client/Cart/CartController": "S-041",
    "Api/Client/Coupon/CouponController": "S-042",
    "Api/Dashboard/Coupon/CouponController": "S-042",
    "Api/Client/Order/OrderController": "S-043/S-044",
    "Api/Provider/Order/OrderController": "S-045",
    "Api/Dashboard/Order/OrderController": "S-046",
    "Api/Client/Order/ReturnOrderController": "S-047",
    "Api/Provider/Order/ReturnOrderController": "S-047",
    "Api/Dashboard/Order/ReturnOrderController": "S-047",
    "Api/Client/Rate/RateController": "S-048",
    "Api/Provider/Rate/RateController": "S-048",
    "Api/Dashboard/Rate/RateController": "S-048",
    "Api/Client/Wallet/WalletController": "S-049",
    "Api/Provider/Wallet/WalletController": "S-049",
    "Api/Dashboard/Wallet/WalletController": "S-049",
    "Api/Dashboard/Wallet/WithdrawalController": "S-050",
    "Api/Client/Notification/NotificationController": "S-051",
    "Api/Provider/Notification/NotificationController": "S-051",
    "Api/Dashboard/Notification/NotificationController": "S-052",
    "Api/Dashboard/Home/HomeController": "S-053",
    "Api/Provider/Home/HomeController": "S-053",
}
CHECKOUT_METHODS = {"store", "isPayment", "is_payment", "payment"}

rows, counts, unmapped = [], collections.Counter(), []
for x in routes:
    action = x["action"] or "Closure"
    ctrl, _, meth = action.partition("@")
    rel = ctrl.split("Controllers\\")[-1].replace("\\", "/")
    story = CTRL.get(rel)
    if story is None:
        story = "S-054" if not x["uri"].startswith("api/") else None
    if story == "S-043/S-044":
        story = "S-043" if meth in CHECKOUT_METHODS else "S-044"
    if story is None:
        unmapped.append((x["method"], x["uri"], action))
        continue
    counts[story] += 1
    rows.append((story, x["method"], "/" + x["uri"].lstrip("/"), rel + ("@" + meth if meth else "")))

rows.sort()
with open(out, "w", encoding="utf-8") as f:
    f.write("# Route → story manifest\n\nGenerated from `php artisan route:list --json` on the analysed Laravel code "
            "(identical application code to `origin/release`). One row per Laravel route; the .NET route-table gate "
            "(D23) and story sizing (§6.1) are checked against this file. Approved additions are listed in "
            "`approved-route-additions.md`, not here.\n\n")
    f.write("| Story | Routes |\n|---|---|\n")
    for s in sorted(counts):
        f.write(f"| {s} | {counts[s]} |\n")
    f.write(f"| **Total** | **{sum(counts.values())}** |\n\n")
    f.write("| Story | Method | URI | Laravel action |\n|---|---|---|---|\n")
    for s, m, u, a in rows:
        f.write(f"| {s} | {m} | `{u}` | `{a}` |\n")
print("total", sum(counts.values()), "unmapped", len(unmapped))
for u in unmapped:
    print("UNMAPPED", u)
for s in sorted(counts):
    print(s, counts[s])
