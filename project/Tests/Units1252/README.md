# bug-1252 unit tests (local, never in PR)

OsData set-completed event vacuum gate. Bug card: `../../../Bugs/bug-1252.md`.
TZ: `Reviews/review-20261218-1252-tz-v1.md` (approve). Fix under test (not yet written):
`isSetFinished = set.HasSecuritiesWithLoaders() && set.IsLoadFinished()` in
`OsDataMaster.CheckLoadCompletedStates`.

## Seam

Reflection call of private `CheckLoadCompletedStates` on `GetUninitializedObject(OsDataMaster)`;
seeded: `_setsLocker`, `_loadEventsLocker`, `_setLoadCompletedStates`, `_securityLoadCompletedStates`,
`Sets`, `_setLoadCompleted` (lesson BUG-0117: uninitialized fields are null).
The watcher thread is never started. Fire counter is the substituted delegate.
`OsDataSet`/`SecurityTfLoader` are uninitialized too (their ctors do disk I/O / spawn the
set worker thread); `SecurityToLoad`/`DataPie` use ctors (pure).

## Tests

| id | Covers | Status at base cb6bd7232 |
|---|---|---|
| U1_EmptySet_On_NoSetEvent | empty On-set: 0 fires, no finished=true cache (fix behaviour) | RED — vacuum fire {set@0} |
| U2_InProgressSet_NoFire | 1 security/1 loader Status=Loading, PiecesToLoad()=4 (Z2): no fire, real loader percent visible (25) | GREEN pin |
| U3_CompletedSet_NoRepeat | completed set over two ticks: exactly 1 fire, percent=2/4=50 (real) | GREEN pin |
| U4_CompletedBeforeWatcher_SingleFire | empty edge cache + completed non-empty set: exactly 1 fire (BC) | GREEN pin |
| U5_SecurityWithoutLoaders_NoSetEvent | security with empty SecLoaders, On: 0 fires (fix behaviour) | RED — vacuum fire {set@0} |

U1/U5 encode the post-fix behaviour and are the RED core; U2/U3/U4 must stay GREEN
on base and on the fix. After the fix lands: U1/U5 flip GREEN, U3 percent stays 50.

## Run

```powershell
dotnet build .\bug1252-tests.csproj -c Debug    # EngineBin = wt-bug-1252-red (cb6bd7232)
.\bin\Debug\Units1252.exe                       # exit code = number of failures
# fix phase: dotnet build .\bug1252-tests.csproj -p:EngineBin=<fix bin dir>
```

## Evidence

- `run-red-cb6bd7232-20261218-0504.txt` — RED on base: pass=3 fail=2 (exit 2).
  U1/U5 fail on the vacuum fire itself; U2/U3/U4 green.
- Harness links `wt-bug-1252-red\project\OsEngine\bin\Debug\OsEngine.dll` (built at detached
  cb6bd7232; tree clean, `git rev-parse HEAD` = cb6bd7232492a91cfe5779d89bd250b7b227d80e).
- Deterministic: fire state is injected, no threads, no timing; two runs byte-identical.
- No disk residue in the repo: no engine ctor/ctor threads run; `Data\` paths never created
  (uninitialized OsDataSet/SecurityTfLoader, pure DataPie/SecurityToLoad ctors).
