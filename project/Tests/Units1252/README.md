# Units1252 — RED tests for the empty-set vacuum fire

Standalone console test harness (not part of the solution). Covers the completed-event
gate for sets without loadable securities: U1 empty set, U2 in-progress set, U3 no-repeat
completion, U4 completed-before-watcher, U5 securities without loaders.

Build (references OsEngine through the project at `..\..\OsEngine\OsEngine.csproj`;
restore first if `obj` is absent):

```
dotnet restore .\Units1252.csproj
dotnet build .\Units1252.csproj
```

Run from the output folder:

```
cd bin\Debug
.\Units1252.exe
```

Exit code = number of failed cases.

RED run on base cb6bd7232 (engine sources unmodified): U1 and U5 FAIL (vacuum fire
with percent=0 at the completed-event gate), U2/U3/U4 PASS. Exit code 2.
Log: `run-red-cb6bd7232.txt`.

After the fix (gate `isSetFinished = set.HasSecuritiesWithLoaders() && set.IsLoadFinished()`
in `CheckLoadCompletedStates`), all five cases must PASS. Rebuild and rerun the same way.
