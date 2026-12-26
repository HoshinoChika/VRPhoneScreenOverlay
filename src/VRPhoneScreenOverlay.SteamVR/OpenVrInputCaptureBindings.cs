using System.Text.Json.Nodes;

namespace VRPhoneScreenOverlay.SteamVR;

internal static class OpenVrInputCaptureBindings
{
    public const string ActionSet = "/actions/phonecapture";
    private const string _button = ActionSet + "/in/button";
    private const string _scalar = ActionSet + "/in/scalar";
    private const string _axis = ActionSet + "/in/axis";

    public static void Add(JsonNode binding, OpenVrControllerHand hand, JsonNode? fallback = null, JsonNode? profile = null)
    {
        string handName = hand == OpenVrControllerHand.Left ? "left" : "right";
        string prefix = "/user/hand/" + handName;
        JsonArray? previous = binding["bindings"]?[ActionSet]?["sources"] as JsonArray;
        JsonArray sources = [];
        HashSet<string>? selectedPaths = fallback is null ? null : new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> components = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> physicalSlots = new(StringComparer.OrdinalIgnoreCase);
        // Selected user/default semantics win. Fallback fills absent physical
        // controls; driver metadata can additionally expose raw analog slots.
        AddBindingSources(binding, missingPathsOnly: false);
        if (fallback is not null) { AddBindingSources(fallback, missingPathsOnly: true); }
        if (profile?["input_source"] is JsonObject inputs)
        {
            foreach ((string path, JsonNode? description) in inputs)
            {
                string? side = description?["side"]?.GetValue<string>();
                string? mode = description?["type"]?.GetValue<string>();
                if (!path.StartsWith("/input/", StringComparison.Ordinal) ||
                    path.Contains("..", StringComparison.Ordinal) ||
                    (side is not null && side != handName) ||
                    mode is not ("button" or "trigger" or "joystick" or "trackpad"))
                {
                    continue;
                }
                string slot = mode is "joystick" or "trackpad" ? "position" : mode == "trigger" ? "pull" : "click";
                if (!physicalSlots.Add(prefix + path + "|" + slot)) { continue; }
                JsonObject? existingMode = sources.OfType<JsonObject>().FirstOrDefault(source =>
                    source["path"]?.GetValue<string>() == prefix + path && source["mode"]?.GetValue<string>() == mode);
                if (existingMode?["inputs"] is JsonObject existingInputs)
                {
                    existingInputs[slot] = new JsonObject { ["output"] = OutputForSlot(slot) };
                    continue;
                }
                sources.Add(new JsonObject
                {
                    ["path"] = prefix + path,
                    ["mode"] = mode,
                    ["inputs"] = new JsonObject { [slot] = new JsonObject { ["output"] = OutputForSlot(slot) } },
                });
            }
        }
        if (previous is not null)
        {
            AddSources(previous, missingSlotsOnly: true);
            foreach (JsonNode? source in previous)
            {
                string? path = source?["path"]?.GetValue<string>();
                if (path is not null && !path.StartsWith(prefix + "/", StringComparison.Ordinal)) { sources.Add(source!.DeepClone()); }
            }
        }
        binding["bindings"]![ActionSet] = new JsonObject { ["sources"] = sources };

        void AddBindingSources(JsonNode document, bool missingPathsOnly)
        {
            if (document["bindings"] is not JsonObject sets) { return; }
            AddSources(sets["/actions/main"]?["sources"] as JsonArray, missingPathsOnly);
            foreach ((string name, JsonNode? set) in sets)
            {
                if (name is not "/actions/main" and not ActionSet)
                { AddSources(set?["sources"] as JsonArray, missingPathsOnly); }
            }
        }

        void AddSources(JsonArray? existing, bool missingPathsOnly = false, bool missingSlotsOnly = false)
        {
            if (existing is null) { return; }
            foreach (JsonNode? source in existing)
            {
                string? path = source?["path"]?.GetValue<string>();
                if (path is null || !path.StartsWith(prefix + "/input/", StringComparison.Ordinal) ||
                    source?["inputs"] is not JsonObject inputSlots || (missingPathsOnly && selectedPaths!.Contains(path))) { continue; }
                JsonObject captured = [];
                JsonObject copy = new(source.Options);
                foreach ((string key, JsonNode? value) in source.AsObject())
                { copy.Add(key, ReferenceEquals(value, inputSlots) ? captured : value?.DeepClone()); }
                OpenVrBindingParameterPolicy.KeepSamplingParameters(copy);
                string mode = copy["mode"]?.GetValue<string>() ?? "unknown";
                string parameters = copy["parameters"]?.ToJsonString() ?? "";
                foreach ((string slot, JsonNode? input) in inputSlots)
                {
                    if (input?["output"] is not null)
                    {
                        string physicalSlot = slot is "long" or "double" ? "click" : slot;
                        if (missingSlotsOnly && physicalSlots.Contains(path + "|" + physicalSlot)) { continue; }
                        if (!components.Add(path + "|" + mode + "|" + physicalSlot + "|" + parameters)) { continue; }
                        captured[physicalSlot] = new JsonObject { ["output"] = OutputForSlot(physicalSlot) };
                        physicalSlots.Add(path + "|" + physicalSlot);
                    }
                }
                if (captured.Count > 0)
                {
                    sources.Add(copy);
                    if (!missingPathsOnly && !missingSlotsOnly) { selectedPaths?.Add(path); }
                }
            }
        }
    }

    private static string OutputForSlot(string slot) => slot switch
    {
        "position" => _axis,
        "pull" or "value" or "force" => _scalar,
        _ => _button,
    };
}
