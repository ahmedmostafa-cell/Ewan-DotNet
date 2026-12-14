"""Generate the dashboard permission catalog (R-03 FR-001) from route-story-manifest.md.

Each dashboard route becomes {method, uri, access, key}:
  anonymous  - login
  authenticated - any valid token, whatever the account (logout: a retired or wrong account can always sign out, Q-05 F305)
  staff      - any active staff member (session, profile, notifications, own permissions, side bar, home statistics)
  permission - key "{resource}.{action}": Laravel resource actions use the first URI segment; other controller
               actions use their controller's resource and GET->index, DELETE->destroy, POST/PUT/PATCH->update.
V2 dashboard routes (/api/v2/dashboard/, auth:api only in Laravel) are gated with the keys of their V1 counterparts
(S-037 decision 9); the V2 product verification actions use the product keys.
Dashboard routes .NET adds (docs/architecture/approved-route-additions.md) are listed in ADDITIONS with their key.
Run from the repository root: python docs/dotnet-migration/tools/permission_catalog.py
"""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
MANIFEST = ROOT / "docs" / "dotnet-migration" / "route-story-manifest.md"
OUT = ROOT / "src" / "Ewan.Application" / "Authorization" / "dashboard-permissions.json"
PREFIX = "/api/dashboard/"
V2_PREFIX = "/api/v2/dashboard/"
ROW = re.compile(r"^\| (\S+) \| (.+?) \| `([^`]+)` \| `([^`]+)` \|\s*$")
RESOURCE_ACTIONS = {"index", "store", "show", "update", "destroy"}
ANONYMOUS = {"Auth/AuthController@login"}
STAFF_CONTROLLERS = ("Profile/", "Notification/", "Home/")
# Controllers without resource actions get an explicit resource.
CONTROLLER_RESOURCE = {"Wallet/WalletController": "wallet"}
# Actions whose HTTP verb hides what they do (Laravel quirks), or that act on others' data.
ACTION_KEY = {
    "Manager/ManagerController@active": "managers.update",           # GET that toggles a manager's status
    "Notification/NotificationController@store": "notifications.store",  # sends a push to all users (S-052)
    "V2/Product/ProductVerificationController@stats": "products.index",
    "V2/Product/ProductVerificationController@show": "products.show",
    "V2/Product/ProductVerificationController@verify": "products.update",
    "V2/Product/ProductVerificationController@reject": "products.update",
}
AUTHENTICATED = {"Auth/AuthController@logout"}
STAFF_ACTIONS = {"Manager/ManagerController@sideBar",
                 "Manager/ManagerController@getMyPermissions", "Manager/ManagerController@getMyControlPermissions",
                 # F-04 decision 5 (F303, F304, F500): read-only reference lists every staff screen needs (pickers, filters).
                 # The paginated countries list stays countries.index: it is the Countries screen (side bar entry).
                 "Country/CountryController@getCountriesWithoutPagination",
                 "Country/CountryController@getCities", "City/CityController@getCitiesWithoutPagination",
                 "City/CityController@getDistricts", "District/DistrictController@getDistrictsWithoutPagination",
                 "Category/CategoryController@categoryTree"}
# Approved dashboard additions (no Laravel route): (method, uri, key, action).
ADDITIONS = [
    ("GET", "/api/dashboard/delivery_agents", "delivery_agents.index", "F-01 DeliveryAgentEndpoints@index"),
    ("POST", "/api/dashboard/delivery_agents", "delivery_agents.store", "F-01 DeliveryAgentEndpoints@store"),
    ("GET", "/api/dashboard/delivery_agents_without_pagination", "delivery_agents.index", "F-01 DeliveryAgentEndpoints@active"),
    ("GET", "/api/dashboard/delivery_agents/{delivery_agent}", "delivery_agents.show", "F-01 DeliveryAgentEndpoints@show"),
    ("PUT", "/api/dashboard/delivery_agents/{delivery_agent}", "delivery_agents.update", "F-01 DeliveryAgentEndpoints@update"),
    ("PATCH", "/api/dashboard/delivery_agents/{delivery_agent}", "delivery_agents.update", "F-01 DeliveryAgentEndpoints@update"),
    ("DELETE", "/api/dashboard/delivery_agents/{delivery_agent}", "delivery_agents.destroy", "F-01 DeliveryAgentEndpoints@destroy"),
    ("GET", "/api/dashboard/delivery_agents/{delivery_agent}/sheet", "delivery_agents.show", "F-02 DashboardOrderEndpoints@sheet"),
    ("POST", "/api/dashboard/orders/assign_delivery_agent", "orders.assign_delivery", "F-02 DashboardOrderEndpoints@assign"),
    ("POST", "/api/dashboard/orders/unassign_delivery_agent", "orders.assign_delivery", "F-02 DashboardOrderEndpoints@unassign"),
    ("POST", "/api/dashboard/orders/{order}/mark_delivered", "orders.assign_delivery", "F-03 DashboardOrderEndpoints@markDelivered"),
    ("GET", "/api/dashboard/accounting/vendors", "accounting.index", "F-04 VendorStatementEndpoints@index"),
    ("GET", "/api/dashboard/accounting/vendors/{provider}", "accounting.show", "F-04 VendorStatementEndpoints@show"),
    ("POST", "/api/dashboard/accounting/vendors/{provider}/payouts", "accounting.payout", "F-04 VendorStatementEndpoints@payout"),
    ("GET", "/api/dashboard/cash_collections/pending", "cash_collections.index", "F-05 CashCollectionEndpoints@pending"),
    ("GET", "/api/dashboard/cash_collections", "cash_collections.index", "F-05 CashCollectionEndpoints@index"),
    ("POST", "/api/dashboard/cash_collections", "cash_collections.store", "F-05 CashCollectionEndpoints@store"),
    ("POST", "/api/dashboard/cash_collections/{collection}/correct", "cash_collections.update", "F-05 CashCollectionEndpoints@correct"),
    ("POST", "/api/dashboard/client/{client}/ban", "client.ban", "G-06 DashboardPeopleEndpoints@ban"),
    ("POST", "/api/dashboard/client/{client}/unban", "client.ban", "G-06 DashboardPeopleEndpoints@unban"),
]


def segment(uri):
    return uri.replace(V2_PREFIX, PREFIX)[len(PREFIX):].split("/")[0]


def main():
    routes = []
    for line in MANIFEST.read_text(encoding="utf-8").splitlines():
        m = ROW.match(line)
        if not m or not m.group(3).startswith((PREFIX, V2_PREFIX)):
            continue
        methods = [x for x in m.group(2).split("|") if x != "HEAD"]
        action = m.group(4).replace("Api/Dashboard/", "").replace("Api/V2/Dashboard/", "V2/")
        for method in methods:
            routes.append((method, m.group(3), action))

    # The resource of each controller = first URI segment of its resource actions.
    resource_of = {}
    for method, uri, action in routes:
        controller, verb = action.split("@")
        if verb in RESOURCE_ACTIONS:
            resource_of.setdefault(controller.removeprefix("V2/"), segment(uri))

    catalog = []
    for method, uri, action in sorted(set(routes), key=lambda r: (r[1], r[0])):
        controller, verb = action.split("@")
        if action in ACTION_KEY:
            entry = {"access": "permission", "key": ACTION_KEY[action]}
        elif action in ANONYMOUS:
            entry = {"access": "anonymous", "key": None}
        elif action in AUTHENTICATED:
            entry = {"access": "authenticated", "key": None}
        elif action in STAFF_ACTIONS or controller.startswith(STAFF_CONTROLLERS):
            entry = {"access": "staff", "key": None}
        else:
            if verb in RESOURCE_ACTIONS:
                key = f"{segment(uri)}.{verb}"
            else:
                act = {"GET": "index", "DELETE": "destroy"}.get(method, "update")
                resource = CONTROLLER_RESOURCE.get(controller) or resource_of.get(controller.removeprefix("V2/"), segment(uri))
                key = f"{resource}.{act}"
            entry = {"access": "permission", "key": key}
        catalog.append({"method": method, "uri": uri, **entry, "action": action})
    for method, uri, key, action in ADDITIONS:
        catalog.append({"method": method, "uri": uri, "access": "permission", "key": key, "action": action})
    catalog.sort(key=lambda c: (c["uri"], c["method"]))

    OUT.write_text(json.dumps(catalog, indent=1, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    print(f"{len(catalog)} entries, {len({c['key'] for c in catalog if c['key']})} permission keys -> {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
