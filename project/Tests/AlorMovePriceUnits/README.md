# AlorMovePriceUnits — parser matrix for the Alor order-move response (BUG-1342 / bug-1342, gap U-1)

In-process units for `AlorServerRealization.TryGetMovedOrderNumber` (`Market/Servers/Alor/AlorServer.cs`).
A successful `PUT /commandapi/warptrans/TRADE/v2/client/orders/actions/limit/{id}` moves the order on FORTS:
the old `NumberMarket` becomes void and the HTTP 200 body carries the live id in `orderNumber` (JSON string per
Alor OpenAPI). The call-site remaps `Order.NumberMarket` from that value, so the parser must accept only
String/Integer tokens and must never throw on hostile bodies.

## Cells

| Cell | Input | Expected |
|---|---|---|
| m01_string_id | `{"message":"success","orderNumber":"123456"}` | true, `123456` |
| m02_integer_id | `{"orderNumber":789}` | true, `789` |
| m03_field_absent | `{"message":"success"}` | false |
| m04_non_json | `not json at all` | false |
| m05_empty | `` (empty) | false |
| m06_null_content | null | false |
| m07_null_token | `{"orderNumber":null}` | false |
| m08_bool_token | `{"orderNumber":true}` | false |
| m09_empty_string_value | `{"orderNumber":""}` | true, `` (call-site treats it as error) |
| m10_float_token | `{"orderNumber":4.5}` | false (Float rejected by the type gate) |
| m11_whitespace_value | `{"orderNumber":" 42 "}` | true, ` 42 ` (no trim: characterization) |
| m12_whitespace_content | ` {"...","orderNumber":"8"} ` | true, `8` (outer whitespace tolerated by JObject) |
| m13_biginteger | `{"orderNumber":99999999999999999999}` | true, `99999999999999999999` (Integer token beyond long, pinned by an actual run) |

## Run

```powershell
dotnet build project\Tests\AlorMovePriceUnits\OsEngine.Alor.MovePriceUnits.csproj
# run the produced exe in a directory holding the engine under test plus its runtime dependencies
# (OsEngine.dll, Newtonsoft.Json.dll), e.g. copy bin\Debug output next to the engine bin
```

Exit codes: 0 GREEN, 1 assertion failure, 2 fatal or method missing. On a build without the fix the method
lookup fails and the stand exits 2 — the matrix is RED on base by construction. The first stdout line prints
`sha256` of the loaded `OsEngine.dll` for provenance.

## Notes

- Not referenced from `OsEngine.sln`, same canon as `OsEngine.MfdParseUnits` (commit 79dbb0823): the stand
  builds and runs standalone, so a PR with it cannot break solution builds.
- `EngineBin` property overrides the reference path: `-p:EngineBin=<path-to-engine-bin>`.
