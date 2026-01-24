namespace Madden08.API.Domain.TableExplorer;

public record TableSchema(string Name, int RecordCount, int FieldCount, string Description = "");
