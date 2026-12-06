# FE-9 — Permission labels and categories: in-use deletes refused (S-032)

**Affects:** Vue Admin (permission label / permission category screens) · **Change size:** none required · **Since:** S-032

All URLs, request fields and response shapes are unchanged (proven against recordings of the Laravel API).

| When | Before (Laravel) | Now | What the admin sees |
|---|---|---|---|
| Deleting a permission **label** that still has categories | The label, **its categories, their permissions and every role's grants of them** were deleted by the database cascade | Refused: **422** `{"status":"fail","data":null,"message":"<something went wrong, try again>"}` | The existing error toast; nothing is deleted. Unused labels delete normally. |
| Deleting a permission **category** that still has permissions | The category, its permissions and the role grants were deleted | Refused the same way | Same. |

A new label or category is placed last in the admin side bar.

## What the dashboard needs to do
Nothing (optionally: tell the admin to move or delete the children first).
