# Project Skills

This file outlines custom skills for the opencode agent to improve development workflows for the Madden 08 Roster Browser project.

### Skill: `new-api-endpoint`

**Description:** Creates a new endpoint in an existing ASP.NET Core controller, following the project's conventions for routing, dependency injection, and return types.

**Parameters:**

*   `controller` (string): The name of the controller to add the endpoint to (e.g., `PlayersController`).
*   `routeName` (string): The name for the route (e.g., `GetPlayerById`).
*   `method` (enum): The HTTP method for the endpoint (`GET`, `POST`, `PUT`, `DELETE`).
*   `returnType` (string): The data type the endpoint will return (e.g., `Player`).

**Steps:**

1.  Locate the specified controller file in `Madden08.Server/Controllers/`.
2.  Add a new public async method with the correct HTTP method attribute (e.g., `[HttpGet("{id}")]`).
3.  Inject the `MaddenService` singleton via the constructor if not already present.
4.  Implement the method body to call the appropriate service method.
5.  Return the result using a standard `IActionResult` type (`Ok()`, `NotFound()`, `BadRequest()`).
6.  Ensure XML documentation comments are added to the new endpoint.

### Skill: `new-react-component`

**Description:** Scaffolds a new React component in the `madden-08-ui` project, adhering to the established code style.

**Parameters:**

*   `name` (string): The PascalCase name of the component (e.g., `PlayerProfile`).
*   `path` (string): The relative path within `src/components/` where the component should be created.
*   `props` (array): A list of props the component will accept.

**Steps:**

1.  Create a new file at `madden-08-ui/src/components/{path}/{name}.jsx`.
2.  Generate a functional component with a named export.
3.  Destructure the `props` in the component's function signature.
4.  Include a basic `useEffect` hook for data fetching, complete with `loading` and `error` state management, as per the project guidelines.
5.  Add a placeholder `div` with a `className` that follows the `kebab-case` convention.

### Skill: `add-mstest-test`

**Description:** Adds a new MSTest unit test to a test class, following the Arrange-Act-Assert pattern.

**Parameters:**

*   `testClass` (string): The name of the test class (e.g., `MaddenAPITests`).
*   `testName` (string): The name of the new test method.
*   `targetMethod` (string): The method in the source code that this test will validate.

**Steps:**

1.  Open the corresponding test file in the `Madden08.API.Tests` project.
2.  Add a new public method annotated with `[TestMethod]`.
3.  Structure the method body with `// Arrange`, `// Act`, and `// Assert` comments.
4.  Under `// Arrange`, initialize the `MaddenAPI` using a `using` statement.
5.  Under `// Act`, call the `targetMethod`.
6.  Under `// Assert`, use `Assert.AreEqual` or other appropriate assertion methods to validate the result.

### Skill: `update-immutable-record`

**Description:** Updates an immutable C# domain record using a `with` expression and persists the change through the API.

**Parameters:**

*   `recordType` (string): The type of the domain record to update (e.g., `Player`).
*   `recordId` (string): The ID of the record to update.
*   `updates` (object): A key-value object of properties to change (e.g., `{ "Weight": 250 }`).

**Steps:**

1.  Read the target record from the `MaddenAPI`.
2.  Create a modified copy using a `with` expression: `var updated = original with { ... };`.
3.  Call the `api.Update(updated)` method to stage the change in memory.
4.  Remind the user that `api.CompactAndSave()` must be called separately to persist the changes to the file.
5.  Log the intended change using the structured logging format.
