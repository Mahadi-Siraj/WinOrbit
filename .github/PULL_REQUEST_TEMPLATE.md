## What does this change?

<!-- A short description. Link the issue it fixes, e.g. "Fixes #12". -->

## How did you check it?

<!-- Tests added/updated, what you tried in the app. Screenshots for anything visual, in dark and light. -->

## Checklist

- [ ] `dotnet build WinOrbit.sln` has no warnings and `dotnet test tests\WinOrbit.Tests` passes
- [ ] New decision logic is in small `internal static` functions with unit tests; a bug fix has a test that failed before the fix
- [ ] Keeps WinOrbit's promises: no telemetry, no admin rights, no injection or hooks in other processes, no NuGet packages, nothing goes online without opt-in (and through `Services/Network.cs`)
- [ ] Old settings files still load (new settings have safe defaults)
- [ ] Island changes checked on all four screen edges, every shape, and with Reduced Motion on
- [ ] Nothing is polled while nobody is looking at it
- [ ] [User guide](../docs/USER-GUIDE.md) updated for anything a user can see; [privacy audit](../docs/PRIVACY.md) updated if it reads personal data or goes online
- [ ] Nothing unfinished is described as finished
