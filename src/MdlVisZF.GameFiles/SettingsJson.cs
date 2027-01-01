using System.Text.Json.Serialization;

namespace MdlVisZF.GameFiles;

[JsonSerializable(typeof(GameFolders))]
[JsonSerializable(typeof(ModelShelf))]
internal partial class SettingsJson : JsonSerializerContext { }
