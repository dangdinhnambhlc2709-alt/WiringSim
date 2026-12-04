using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;

namespace WiringSim.Models.Serialization;

public sealed class CircuitDocumentDto
{
    public string FormatVersion { get; set; } = "WiringSim-3.0";
    public string Title { get; set; } = "WiringSim";
    public DateTime SavedAt { get; set; } = DateTime.Now;
    public List<ComponentDto> Components { get; set; } = new();
    public List<WireDto> Wires { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SchematicSymbolDto>? SchematicSymbols { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SchematicWireDto>? SchematicWires { get; set; }
}

public sealed class SchematicPinDto
{
    public string Id { get; set; } = string.Empty;
    public string? LinkedTerminalId { get; set; }
}

public sealed class SchematicSymbolDto
{
    public string Id { get; set; } = string.Empty;
    public string SymbolType { get; set; } = string.Empty;
    public string CustomTag { get; set; } = string.Empty;
    public string? LinkedComponentId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public int RotationAngle { get; set; }
    public List<SchematicPinDto>? Pins { get; set; }
}

public sealed class SchematicWireDto
{
    public string Id { get; set; } = string.Empty;
    public string FromSymbolId { get; set; } = string.Empty;
    public string FromPinId { get; set; } = string.Empty;
    public string ToSymbolId { get; set; } = string.Empty;
    public string ToPinId { get; set; } = string.Empty;
    public WireColorPreset ColorPreset { get; set; }
    public double? StrokeWidth { get; set; }
    public List<WaypointDto>? Waypoints { get; set; }
}

public sealed class ComponentDto
{
    public string Id { get; set; } = string.Empty;
    public string TypeKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public double X { get; set; }
    public double Y { get; set; }
    public int RotationAngle { get; set; }
    public bool IsFlippedHorizontal { get; set; }
    public bool IsFlippedVertical { get; set; }
    public Dictionary<string, string> Properties { get; set; } = new();
}

public sealed class WaypointDto
{
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class WireDto
{
    public string Id { get; set; } = string.Empty;
    public string FromComponentId { get; set; } = string.Empty;
    public string FromTerminalId { get; set; } = string.Empty;
    public string ToComponentId { get; set; } = string.Empty;
    public string ToTerminalId { get; set; } = string.Empty;
    public WireColorPreset ColorPreset { get; set; }
    [JsonPropertyName("strokeWidth")]
    public double? StrokeWidth { get; set; }
    public List<WaypointDto>? Waypoints { get; set; }
}

/// <summary>
/// Lưu / nạp sơ đồ mạch ra tệp .json và tạo ảnh chụp bộ nhớ tức thời phục vụ Undo / Redo.
/// </summary>
public static class CircuitSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions CompactOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public static string SerializeToJsonString(
        IReadOnlyList<ElectricalComponent> components,
        IReadOnlyList<WireModel> wires,
        string title = "WiringSim",
        bool indented = false,
        IReadOnlyList<SchematicSymbol>? schematicSymbols = null,
        IReadOnlyList<SchematicWire>? schematicWires = null,
        bool includeTimestamp = true)
    {
        var doc = new CircuitDocumentDto
        {
            Title = title,
            SavedAt = includeTimestamp ? DateTime.Now : DateTime.UnixEpoch
        };

        foreach (var comp in components)
        {
            doc.Components.Add(new ComponentDto
            {
                Id = comp.Id,
                TypeKey = comp.TypeKey,
                DisplayName = comp.DisplayName,
                X = comp.X,
                Y = comp.Y,
                RotationAngle = comp.RotationAngle,
                IsFlippedHorizontal = comp.IsFlippedHorizontal,
                IsFlippedVertical = comp.IsFlippedVertical,
                Properties = comp.ExportProperties()
            });
        }

        foreach (var wire in wires)
        {
            doc.Wires.Add(new WireDto
            {
                Id = wire.Id,
                FromComponentId = wire.TerminalA.Owner.Id,
                FromTerminalId = wire.TerminalA.Id,
                ToComponentId = wire.TerminalB.Owner.Id,
                ToTerminalId = wire.TerminalB.Id,
                ColorPreset = wire.ColorPreset,
                StrokeWidth = Math.Round(wire.StrokeWidth, 2),
                Waypoints = wire.Waypoints.Count > 0
                    ? wire.Waypoints.Select(p => new WaypointDto { X = Math.Round(p.X, 1), Y = Math.Round(p.Y, 1) }).ToList()
                    : null
            });
        }

        if (schematicSymbols is { Count: > 0 })
        {
            doc.SchematicSymbols = new List<SchematicSymbolDto>(schematicSymbols.Count);
            foreach (var sym in schematicSymbols)
            {
                doc.SchematicSymbols.Add(new SchematicSymbolDto
                {
                    Id = sym.Id,
                    SymbolType = sym.SymbolType.ToString(),
                    CustomTag = sym.CustomTag,
                    LinkedComponentId = sym.LinkedComponentId,
                    X = Math.Round(sym.X, 1),
                    Y = Math.Round(sym.Y, 1),
                    RotationAngle = sym.RotationAngle,
                    Pins = sym.Pins.Select(p => new SchematicPinDto
                    {
                        Id = p.Id,
                        LinkedTerminalId = p.LinkedTerminalId
                    }).ToList()
                });
            }
        }

        if (schematicWires is { Count: > 0 })
        {
            doc.SchematicWires = new List<SchematicWireDto>(schematicWires.Count);
            foreach (var sw in schematicWires)
            {
                doc.SchematicWires.Add(new SchematicWireDto
                {
                    Id = sw.Id,
                    FromSymbolId = sw.PinA.Owner.Id,
                    FromPinId = sw.PinA.Id,
                    ToSymbolId = sw.PinB.Owner.Id,
                    ToPinId = sw.PinB.Id,
                    ColorPreset = sw.ColorPreset,
                    StrokeWidth = Math.Round(sw.StrokeWidth, 2),
                    Waypoints = sw.Waypoints.Count > 0
                        ? sw.Waypoints.Select(p => new WaypointDto { X = Math.Round(p.X, 1), Y = Math.Round(p.Y, 1) }).ToList()
                        : null
                });
            }
        }

        return JsonSerializer.Serialize(doc, indented ? JsonOptions : CompactOptions);
    }

    public static (List<ElectricalComponent> Components, List<WireModel> Wires, string Title) DeserializeFromJsonString(string json)
    {
        var (comps, wires, _, _, title) = DeserializeFullFromJsonString(json);
        return (comps, wires, title);
    }

    public static (
        List<ElectricalComponent> Components,
        List<WireModel> Wires,
        List<SchematicSymbol> SchematicSymbols,
        List<SchematicWire> SchematicWires,
        string Title) DeserializeFullFromJsonString(string json)
    {
        var doc = JsonSerializer.Deserialize<CircuitDocumentDto>(json, JsonOptions)
                  ?? throw new InvalidDataException("Invalid JSON document.");

        var components = new List<ElectricalComponent>();
        var byId = new Dictionary<string, ElectricalComponent>(StringComparer.OrdinalIgnoreCase);

        foreach (var dto in doc.Components)
        {
            var instance = ComponentRegistry.Create(dto.TypeKey);
            typeof(ElectricalComponent)
                .GetProperty(nameof(ElectricalComponent.Id))!
                .SetValue(instance, string.IsNullOrWhiteSpace(dto.Id) ? instance.Id : dto.Id);

            if (!string.IsNullOrWhiteSpace(dto.DisplayName))
                instance.DisplayName = dto.DisplayName;

            instance.X = dto.X;
            instance.Y = dto.Y;
            instance.RotationAngle = dto.RotationAngle;
            instance.IsFlippedHorizontal = dto.IsFlippedHorizontal;
            instance.IsFlippedVertical = dto.IsFlippedVertical;

            if (dto.Properties is not null)
                instance.ImportProperties(dto.Properties);

            components.Add(instance);
            byId[instance.Id] = instance;
        }

        var wires = new List<WireModel>();
        foreach (var wDto in doc.Wires)
        {
            if (!byId.TryGetValue(wDto.FromComponentId, out var compA) ||
                !byId.TryGetValue(wDto.ToComponentId, out var compB))
                continue;

            var termA = ResolveTerminalCompatible(compA, wDto.FromTerminalId);
            var termB = ResolveTerminalCompatible(compB, wDto.ToTerminalId);
            if (termA is null || termB is null || termA == termB)
                continue;

            var waypoints = wDto.Waypoints?.Select(wp => new SimPoint(wp.X, wp.Y));
            double strokeWidth = wDto.StrokeWidth is > 0.5 and <= 8.0
                ? wDto.StrokeWidth.Value
                : WireModel.DefaultControlStrokeWidth;
            wires.Add(new WireModel(termA, termB, wDto.ColorPreset, waypoints, strokeWidth));
        }

        var schematicSymbols = new List<SchematicSymbol>();
        var symById = new Dictionary<string, SchematicSymbol>(StringComparer.OrdinalIgnoreCase);
        if (doc.SchematicSymbols is { Count: > 0 })
        {
            foreach (var sDto in doc.SchematicSymbols)
            {
                if (!Enum.TryParse<SchematicSymbolType>(sDto.SymbolType, true, out var symType))
                    continue;

                var sym = SchematicSymbolFactory.Create(symType, sDto.X, sDto.Y);
                if (!string.IsNullOrWhiteSpace(sDto.Id))
                    sym.Id = sDto.Id;
                if (!string.IsNullOrWhiteSpace(sDto.CustomTag))
                    sym.CustomTag = sDto.CustomTag;
                sym.LinkedComponentId = sDto.LinkedComponentId;
                sym.RotationAngle = sDto.RotationAngle;

                if (sDto.Pins is not null)
                {
                    foreach (var pDto in sDto.Pins)
                    {
                        var pin = sym.GetPin(pDto.Id);
                        if (pin is not null)
                            pin.LinkedTerminalId = pDto.LinkedTerminalId;
                    }
                }

                schematicSymbols.Add(sym);
                symById[sym.Id] = sym;
            }
        }

        var schematicWires = new List<SchematicWire>();
        if (doc.SchematicWires is { Count: > 0 })
        {
            foreach (var swDto in doc.SchematicWires)
            {
                if (!symById.TryGetValue(swDto.FromSymbolId, out var symA) ||
                    !symById.TryGetValue(swDto.ToSymbolId, out var symB))
                    continue;

                var pinA = symA.GetPin(swDto.FromPinId);
                var pinB = symB.GetPin(swDto.ToPinId);
                if (pinA is null || pinB is null || pinA == pinB)
                    continue;

                var wps = swDto.Waypoints?.Select(wp => new SimPoint(wp.X, wp.Y));
                double swWidth = swDto.StrokeWidth is > 0.5 and <= 6.0 ? swDto.StrokeWidth.Value : 2.0;
                var wire = new SchematicWire(pinA, pinB, swDto.ColorPreset, wps, swWidth);
                if (!string.IsNullOrWhiteSpace(swDto.Id))
                    wire.Id = swDto.Id;
                schematicWires.Add(wire);
            }
        }

        return (components, wires, schematicSymbols, schematicWires, doc.Title);
    }

    public static void SaveToFile(
        string filePath,
        IReadOnlyList<ElectricalComponent> components,
        IReadOnlyList<WireModel> wires,
        string title = "WiringSim",
        IReadOnlyList<SchematicSymbol>? schematicSymbols = null,
        IReadOnlyList<SchematicWire>? schematicWires = null)
    {
        string json = SerializeToJsonString(components, wires, title, indented: true, schematicSymbols, schematicWires);
        File.WriteAllText(filePath, json);
    }

    public static (List<ElectricalComponent> Components, List<WireModel> Wires, string Title) LoadFromFile(string filePath)
    {
        string json = File.ReadAllText(filePath);
        return DeserializeFromJsonString(json);
    }

    public static (
        List<ElectricalComponent> Components,
        List<WireModel> Wires,
        List<SchematicSymbol> SchematicSymbols,
        List<SchematicWire> SchematicWires,
        string Title) LoadFullFromFile(string filePath)
    {
        string json = File.ReadAllText(filePath);
        return DeserializeFullFromJsonString(json);
    }

    private static Terminal? ResolveTerminalCompatible(ElectricalComponent comp, string terminalId)
    {
        var direct = comp.GetTerminal(terminalId);
        if (direct is not null) return direct;

        string idUp = terminalId.ToUpperInvariant();

        // Tương thích ngược nút nhấn LA38 (1/2/3/4 cũ -> 11/12/23/24 mới)
        if (comp is WiringSim.Models.Components.Control.PushButtonComponent)
        {
            return idUp switch
            {
                "1" => comp.GetTerminal("11"),
                "2" => comp.GetTerminal("12"),
                "3" => comp.GetTerminal("23"),
                "4" => comp.GetTerminal("24"),
                _ => null
            };
        }

        // Tương thích ngược công tắc hành trình ME-8104 (13/14/21/22 cũ -> 3/4/1/2 mới)
        if (comp is WiringSim.Models.Components.Control.LimitSwitchComponent)
        {
            return idUp switch
            {
                "13" => comp.GetTerminal("3"),
                "14" => comp.GetTerminal("4"),
                "21" => comp.GetTerminal("1"),
                "22" => comp.GetTerminal("2"),
                _ => null
            };
        }

        return idUp switch
        {
            "NC1" or "NO1" => comp.GetTerminal("COM"),
            "NC2" => comp.GetTerminal("NC"),
            "NO2" => comp.GetTerminal("NO"),
            _ => null
        };
    }
}

/// <summary>
/// Quản lý lịch sử Hoàn tác (Undo) &amp; Làm lại (Redo) chuẩn phần mềm CAD.
/// </summary>
public sealed class CircuitHistoryManager
{
    private const int MaxHistoryDepth = 50;
    private readonly List<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();
    private string _currentSnapshot = string.Empty;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public event Action? StateChanged;

    public void Reset(
        IReadOnlyList<ElectricalComponent> components,
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<SchematicSymbol>? schematicSymbols = null,
        IReadOnlyList<SchematicWire>? schematicWires = null)
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _currentSnapshot = CircuitSerializer.SerializeToJsonString(
            components,
            wires,
            schematicSymbols: schematicSymbols,
            schematicWires: schematicWires,
            includeTimestamp: false);
        StateChanged?.Invoke();
    }

    public bool RecordSnapshot(
        IReadOnlyList<ElectricalComponent> components,
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<SchematicSymbol>? schematicSymbols = null,
        IReadOnlyList<SchematicWire>? schematicWires = null)
    {
        string next = CircuitSerializer.SerializeToJsonString(
            components,
            wires,
            schematicSymbols: schematicSymbols,
            schematicWires: schematicWires,
            includeTimestamp: false);
        if (next == _currentSnapshot) return false;

        if (!string.IsNullOrEmpty(_currentSnapshot))
        {
            _undoStack.Add(_currentSnapshot);
            if (_undoStack.Count > MaxHistoryDepth)
                _undoStack.RemoveAt(0);
        }

        _currentSnapshot = next;
        _redoStack.Clear();
        StateChanged?.Invoke();
        return true;
    }

    public (List<ElectricalComponent> Components, List<WireModel> Wires)? Undo()
    {
        var full = UndoFull();
        return full is null ? null : (full.Value.Components, full.Value.Wires);
    }

    public (List<ElectricalComponent> Components, List<WireModel> Wires, List<SchematicSymbol> SchematicSymbols, List<SchematicWire> SchematicWires)? UndoFull()
    {
        if (_undoStack.Count == 0) return null;

        _redoStack.Push(_currentSnapshot);
        string prev = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        _currentSnapshot = prev;
        StateChanged?.Invoke();

        var (comps, wires, syms, sWires, _) = CircuitSerializer.DeserializeFullFromJsonString(prev);
        return (comps, wires, syms, sWires);
    }

    public (List<ElectricalComponent> Components, List<WireModel> Wires)? Redo()
    {
        var full = RedoFull();
        return full is null ? null : (full.Value.Components, full.Value.Wires);
    }

    public (List<ElectricalComponent> Components, List<WireModel> Wires, List<SchematicSymbol> SchematicSymbols, List<SchematicWire> SchematicWires)? RedoFull()
    {
        if (_redoStack.Count == 0) return null;

        _undoStack.Add(_currentSnapshot);
        string next = _redoStack.Pop();
        _currentSnapshot = next;
        StateChanged?.Invoke();

        var (comps, wires, syms, sWires, _) = CircuitSerializer.DeserializeFullFromJsonString(next);
        return (comps, wires, syms, sWires);
    }
}
