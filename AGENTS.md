---
applyTo: '**'
---

# Development Guidelines for Agentic Coding

## Project Structure

This is a full-stack Madden 08 editor with:
- **Madden08.API**: C# .NET 8.0 library (immutable domain records)
- **Madden08.API.Tests**: C# MSTest unit tests
- **Madden08.Server**: C# .NET 9.0 ASP.NET Core API
- **madden-08-ui**: React 19 + Vite frontend

## Build & Test Commands

### C# / .NET
```bash
# Restore all NuGet packages
dotnet restore

# Build entire solution (Release)
dotnet build --configuration release

# Build single project
dotnet build Madden08.API/Madden08.API.csproj

# Run all tests
dotnet test

# Run single test (by method name)
dotnet test --filter "GetCitiesTest"

# Run tests in specific class
dotnet test --filter "FullyQualifiedName~MaddenAPITests"

# Run tests with verbose output
dotnet test --verbosity normal

# Build and test in one command
dotnet build && dotnet test
```

### React / Node.js
```bash
cd madden-08-ui

# Install dependencies
npm install

# Start dev server
npm run dev

# Build for production
npm run build

# Run ESLint
npm run lint

# Preview production build
npm run preview
```

### Running the Full Application
```bash
# Terminal 1: Start .NET API server
dotnet run --project Madden08.Server

# Terminal 2: Start React dev server
cd madden-08-ui
npm run dev
```

## C# Code Style Guidelines

### Type System & Immutability
- **All domain objects are immutable `record` types**
- Use `with` expressions to create modified copies: `player with { Weight = 230 }`
- Domain records implement `IDomainRecord` interface
- Never mutate domain objects directly - use `WithXxx()` helper methods

### Naming Conventions
- **Classes/Interfaces**: PascalCase (`MaddenAPI`, `ITable<T>`)
- **Methods**: PascalCase (`LoadTable`, `Update`)
- **Properties**: PascalCase (`FileName`, `Players`)
- **Private fields**: _camelCase with underscore prefix (`_fileName`, `_handle`)
- **Local variables**: camelCase (`player`, `teamId`)
- **Constants**: PascalCase (`FreeAgencyTeamId`)
- **Parameters**: camelCase (`fileName`, `player`)

### Code Organization
```csharp
// 1. Namespace declarations first (shortest to longest)
using Madden08.API.Domain;

namespace Madden08.API;

// 2. Using directives inside namespace (internal/nested)
using TDB;
using TDB.Table;
using Util;

// 3. Class/interface definition
public class MaddenAPI : IDisposable
{
    // 4. Private fields
    private readonly string _fileName;

    // 5. Public properties (expression-bodied preferred)
    public string FileName => _fileName;

    // 6. Public methods
    public void Close() { }

    // 7. Private helper methods
    private List<T> LoadTable<T>(ITable<T> table) { }
}
```

## Documentation
- Use XML documentation comments for all public APIs:
```csharp
/// <summary>
/// Update a player in the franchise file.
/// </summary>
/// <param name="player">The player to update.</param>
/// <returns>The updated list of players.</returns>
public List<Player> Update(Player player) => ...
```

## Error Handling
- Throw `InvalidOperationException` for invalid state/operations
- Throw `InvalidDataException` for data validation issues
- Throw `ArgumentNullException` for null arguments (with `Nullable` enabled, compiler helps)
- Include descriptive messages with context: "File [ {fileName} ] not found"

## Patterns
```csharp
// Lazy loading with null-coalescing assignment
public List<Player> Players => _players ??= LoadTable(Tables.Players);

// Using pattern for IDisposable resources
using var api = MaddenAPI.Open("file.fra");

// Null-conditional and null-coalescing
var player = players.Find(p => p.ID == id) ?? throw new InvalidDataException($"Player {id} not found");

// String comparison extension
if (name.EqualsIgnoreCase("steelers")) { }
```

## Testing (MSTest)
```csharp
[TestClass]
public class MyTests
{
    [TestCleanup]
    public void Cleanup() { }

    [TestMethod]
    public void MyTest()
    {
        // Arrange
        using var api = MaddenAPI.Open("test.fra");

        // Act
        var result = api.Players.Count;

        // Assert
        Assert.AreEqual(32, result);
    }
}
```

## React/JavaScript Code Style

### Component Style
- Functional components with hooks only
- Destructure props in function signature: `export function PlayerList({ onSelectPlayer })`
- Use named exports for components
- Inline styles as objects: `<div style={{ padding: '1rem' }}>`
- ClassName for CSS classes: `<button className="btn btn-primary">`

### State & Effects
```javascript
const [players, setPlayers] = useState([]);
const [loading, setLoading] = useState(true);

useEffect(() => {
    const fetchData = async () => {
        try {
            setLoading(true);
            const response = await playersApi.getAll();
            setPlayers(response.data);
        } catch (err) {
            setError("Failed to load");
        } finally {
            setLoading(false);
        }
    };
    fetchData();
}, []); // Dependency array
```

### Naming
- Components: PascalCase (`PlayerList`, `PlayerEditor`)
- Functions/Variables: camelCase (`onSelectPlayer`, `filteredPlayers`)
- Constants: UPPER_SNAKE_CASE (`FREE_AGENT_ID`)
- CSS classes: kebab-case (`glass-panel`, `btn-primary`)

### ESLint Configuration
- `no-unused-vars` enforced (uppercase patterns ignored)
- React Hooks rules enforced
- React Refresh enabled for hot reloading

## Architecture Notes

### Immutable Domain Pattern
1. Read data: `var player = api.Players.First(p => p.Id == id)`
2. Modify: `var updated = player.WithWeight(240)`
3. Persist: `api.Update(updated)` (does NOT save to file)
4. Save to disk: `api.CompactAndSave()`

**Critical**: Changes are not persisted until `CompactAndSave()` is called.

### API Server Patterns
- Controllers use dependency injection via constructor
- Services registered as Singletons: `builder.Services.AddSingleton<MaddenService>()`
- Route attributes: `[Route("api/[controller]")]`
- Return `IActionResult` with `Ok()`, `BadRequest()`, `NotFound()`

### Frontend API Integration
- Use Axios for HTTP requests
- Create API client modules in `src/api/`
- Error boundaries and try-catch for async operations
- Loading states for all async operations

## Agent Design Patterns

Agents encapsulate business logic that can be orchestrated, unit‑tested, and reused across the backend and UI layers. A typical agent follows:

```csharp
public interface IAgent : IDisposable
{
    /// <summary>Starts the agent’s primary work loop.</summary>
    void Start();
    /// <summary>Cleans up resources when finished.</summary>
    void Stop();
}
```

Implementation example:

```csharp
public class PlayerSyncAgent : IAgent
{
    private readonly IDataRepository _repo;
    private readonly ILogger<PlayerSyncAgent> _log;
    private CancellationTokenSource _cts = new();

    public PlayerSyncAgent(IDataRepository repo, ILogger<PlayerSyncAgent> log)
    {
        _repo = repo;
        _log = log;
    }

    public void Start() => Task.Run(() => RunAsync(_cts.Token));

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var players = await _repo.GetAllPlayersAsync();
            foreach (var p in players)
                _log.LogInformation("Syncing {PlayerId}", p.Id);

            await Task.Delay(TimeSpan.FromSeconds(30), token);
        }
    }

    public void Stop() => _cts.Cancel();
}
```

The agent receives dependencies via constructor – the hosting service (e.g., `MaddenService`) can register it as a singleton and call `Start` on startup.

## Testing Agents

Unit‑testing an agent focuses on its public methods, not on external services. Use mocks or in‑memory implementations of the repositories:

```csharp
[TestClass]
public class PlayerSyncAgentTests
{
    [TestMethod]
    public async Task Start_ShouldProcessAllPlayers()
    {
        var mockRepo = new Mock<IDataRepository>();
        mockRepo.Setup(r => r.GetAllPlayersAsync()).ReturnsAsync(new List<Player>
            { new("Tom", 99), new("Jerry", 88) });

        var agent = new PlayerSyncAgent(mockRepo.Object, NullLogger.Instance);
        agent.Start();
        await Task.Delay(500); // allow a few loops
        agent.Stop();

        mockRepo.Verify(r => r.GetAllPlayersAsync(), Times.AtLeastOnce());
    }
}
```

Integration tests can host the full ASP.NET Core server and send HTTP requests to endpoints that internally create or invoke agents.

## Debugging & Logging
- Prefer `ILogger<T>` over `Console.WriteLine` – it integrates with ASP.NET logging providers.
- Use structured logs: `_log.LogInformation("{Event}: {Details}", eventName, details)`.
- Wrap long‑running operations in try/catch and log the exception before rethrowing or retrying.
- Provide a `RetryAsync(Func<Task>, int attempts, TimeSpan delay)` helper that captures transient failures.

## Performance Considerations
- Avoid blocking I/O in agents; use async APIs whenever available.
- For CPU‑intensive loops, offload to `Task.Run` and keep the main thread responsive.
- Profile with `dotnet-counters` or Visual Studio Diagnostic Tools when scaling agent workloads.

## CI / Release Notes
- Add a test filter in `dotnet test`:
  ```bash
dotnet test --filter "Agents.*"
  ```
- Ensure the test project references the same NuGet packages as the main solution to avoid version mismatches.
- In GitHub Actions, run:
  ```yaml
  - uses: actions/checkout@v3
    with:
      fetch-depth: 0
  - name: Setup .NET
    uses: actions/setup-dotnet@v1
    with:
      dotnet-version: '8.x'
  - name: Install dependencies and run tests
    run: dotnet test --filter "Agents.*"
  ```

## Documentation Generation
AGENTS.md is consumed by the custom docs generator. Ensure it resides in the repo root so that `docs-gen` can locate it. If you modify any sections, run:
```
docs‑gen build
``` 
and verify the output HTML reflects the new content.
