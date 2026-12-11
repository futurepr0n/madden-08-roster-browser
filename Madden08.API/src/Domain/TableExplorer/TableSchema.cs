namespace Madden08.API.Domain.TableExplorer;

public record TableSchema(string Name, int RecordCount, int FieldCount, string Description = "");

public record FieldSchema(string Name, string FieldType, int Size);
