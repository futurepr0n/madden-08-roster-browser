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
cd Madden08.Server
dotnet run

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

### Documentation

- Use XML documentation comments for all public APIs:
```csharp
/// <summary>
/// Update a player in the franchise file.
/// </summary>
/// <param name="player">The player to update.</param>
/// <returns>The updated list of players.</returns>
public List<Player> Update(Player player) => ...
```

### Error Handling

- Throw `InvalidOperationException` for invalid state/operations
- Throw `InvalidDataException` for data validation issues
- Throw `ArgumentNullException` for null arguments (with `Nullable` enabled, compiler helps)
- Include descriptive messages with context: `"File [ {fileName} ] not found"`

### Patterns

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

### Testing (MSTest)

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
