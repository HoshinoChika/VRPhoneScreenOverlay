using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VRPhoneScreenOverlay.SteamVR;

internal enum OpenVrBindingProfileSource
{
    PackagedDefault,
    CachedUser,
    SavedUser,
}

internal sealed record OpenVrPreparedBindingProfile(
    string ControllerType,
    OpenVrBindingProfileSource Source,
    string RuntimePath);

internal sealed record OpenVrSelectedBindingProfile(
    string ControllerType, OpenVrBindingProfileSource Source, string Path, string? PackagedPath);

internal sealed record OpenVrPreparedInputManifest(
    string ActionManifestPath,
    IReadOnlyList<OpenVrPreparedBindingProfile> Bindings);

public sealed record OpenVrBindingProfileDiagnostic(
    string ControllerType,
    string Source);

public sealed record OpenVrBindingPreparationSnapshot(
    bool Prepared,
    string? Revision,
    OpenVrControllerHand ControllerHand,
    IReadOnlyList<OpenVrBindingProfileDiagnostic> Profiles)
{
    public static OpenVrBindingPreparationSnapshot NotPrepared { get; } = new(
        false,
        null,
        OpenVrControllerHand.Right,
        []);
}

internal sealed class OpenVrBindingProfileStore(
    string packagedActionManifestPath,
    string savedBindingDirectory,
    string runtimeDirectory)
{
    private const string _mainActionSetPath = "/actions/main";
    private const string _legacyPhoneButtonActionSetPath = "/actions/phonebuttons";
    private const string _pointerActionSetPath = "/actions/pointer";
    private const string _phoneButtonStateActionSetPath = "/actions/phonebuttonstate";
    private const string _phonePointerActionPath =
        "/actions/pointer/in/phonepointerpose";
    private const string _phoneButtonStateActionPath =
        "/actions/phonebuttonstate/in/anyphoneinputpressed";
    private static readonly string[] _requiredActionOutputs =
    [
        "/actions/main/in/phoneoverlaygrab",
        "/actions/main/in/phoneoverlaytouch",
        "/actions/main/in/phonepointerpose",
    ];

    private readonly string _packagedActionManifestPath = packagedActionManifestPath;
    private readonly string _savedBindingDirectory = savedBindingDirectory;
    private readonly string _runtimeDirectory = runtimeDirectory;

    public static OpenVrBindingProfileStore CreateDefault()
    {
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string localData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);
        return new OpenVrBindingProfileStore(
            OpenVrBuiltInBindings.EnsureSourceFiles(OpenVrBuiltInBindings.SourceDirectory),
            Path.Combine(documents, "steamvr", "input"),
            Path.Combine(localData, "VRPhoneScreenOverlay", "steamvr"));
    }

    public OpenVrPreparedInputManifest Prepare()
    {
        JsonNode manifest = LoadObject(_packagedActionManifestPath);
        JsonArray defaultBindings = manifest["default_bindings"]?.AsArray() ??
            throw new InvalidDataException("SteamVR 动作清单缺少默认绑定列表");
        IReadOnlyList<OpenVrSelectedBindingProfile> selected = ResolveProfiles(defaultBindings, null);
        string runtimeBindingsDirectory = Path.Combine(_runtimeDirectory, "bindings");
        string cachedBindingsDirectory = Path.Combine(_runtimeDirectory, "user-bindings");
        Directory.CreateDirectory(runtimeBindingsDirectory);
        Directory.CreateDirectory(cachedBindingsDirectory);
        defaultBindings.Clear();
        List<OpenVrPreparedBindingProfile> prepared = [];
        foreach (OpenVrSelectedBindingProfile profile in selected)
        {
            string runtimeBinding = Path.Combine(runtimeBindingsDirectory, $"{profile.ControllerType}.json");
            if (profile.Source == OpenVrBindingProfileSource.SavedUser)
            {
                AtomicCopy(profile.Path, Path.Combine(cachedBindingsDirectory, $"{profile.ControllerType}.json"));
            }
            WriteRuntimeBinding(profile.Path, runtimeBinding, profile.PackagedPath);
            defaultBindings.Add(new JsonObject
            {
                ["controller_type"] = profile.ControllerType,
                ["binding_url"] = $"bindings/{profile.ControllerType}.json",
            });
            prepared.Add(new(profile.ControllerType, profile.Source, runtimeBinding));
        }
        string runtimeManifest = Path.Combine(_runtimeDirectory, "action_manifest.json");
        AtomicWrite(runtimeManifest, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return new OpenVrPreparedInputManifest(runtimeManifest, prepared);
    }

    // Shared, read-only selection for both runtime preparation and instructions.
    internal IReadOnlyList<OpenVrSelectedBindingProfile> ResolveProfiles(string? cachedDirectory = null)
    {
        JsonNode manifest = LoadObject(_packagedActionManifestPath);
        JsonArray defaults = manifest["default_bindings"]?.AsArray() ?? throw new InvalidDataException("Missing default bindings.");
        return ResolveProfiles(defaults, cachedDirectory);
    }

    private List<OpenVrSelectedBindingProfile> ResolveProfiles(JsonArray defaults, string? cachedDirectory)
    {
        string packagedDirectory = Path.GetDirectoryName(_packagedActionManifestPath)!;
        cachedDirectory ??= Path.Combine(_runtimeDirectory, "user-bindings");
        List<OpenVrSelectedBindingProfile> selected = [];
        HashSet<string> known = new(StringComparer.Ordinal);
        foreach (JsonNode? item in defaults)
        {
            string type = item?["controller_type"]?.GetValue<string>() ?? throw new InvalidDataException("Missing controller type.");
            EnsureSafeControllerType(type);
            string packaged = ResolvePackagedBinding(packagedDirectory,
                item?["binding_url"]?.GetValue<string>() ?? throw new InvalidDataException("Missing binding URL."));
            (string path, OpenVrBindingProfileSource source) = SelectBinding(type,
                Path.Combine(_savedBindingDirectory, $"{OpenVrInputManifest.ApplicationKey}_{type}.json"),
                Path.Combine(cachedDirectory, $"{type}.json"), packaged);
            selected.Add(new(type, source, path, packaged));
            known.Add(type);
        }
        if (Directory.Exists(_savedBindingDirectory))
        {
            foreach (string path in Directory.EnumerateFiles(_savedBindingDirectory, "*.json"))
            {
                using JsonDocument? document = ReadSavedBinding(path, out _);
                if (document is null || !TryGetControllerType(document.RootElement, out string type) ||
                    known.Contains(type) || !HasRequiredBindings(document.RootElement)) { continue; }
                EnsureSafeControllerType(type);
                selected.Add(new(type, OpenVrBindingProfileSource.SavedUser, path, null));
                known.Add(type);
            }
        }
        return selected;
    }
    public string GetSavedBindingRevision()
    {
        JsonNode manifest = LoadObject(_packagedActionManifestPath);
        JsonArray defaultBindings = manifest["default_bindings"]?.AsArray() ??
            throw new InvalidDataException("SteamVR 动作清单缺少默认绑定列表");
        using IncrementalHash revision = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        HashSet<string> defaultFileNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (string controllerType in defaultBindings
                     .Select(item => item?["controller_type"]?.GetValue<string>() ??
                         throw new InvalidDataException("SteamVR 默认绑定缺少手柄类型"))
                     .Order(StringComparer.Ordinal))
        {
            EnsureSafeControllerType(controllerType);
            defaultFileNames.Add($"{OpenVrInputManifest.ApplicationKey}_{controllerType}.json");
            revision.AppendData(Encoding.UTF8.GetBytes(controllerType));
        }

        if (Directory.Exists(_savedBindingDirectory))
        {
            foreach (string savedBinding in Directory
                         .EnumerateFiles(_savedBindingDirectory, "*.json")
                         .Order(StringComparer.OrdinalIgnoreCase))
            {
                string fileName = Path.GetFileName(savedBinding);
                byte[] content;
                if (defaultFileNames.Contains(fileName) || fileName.StartsWith(OpenVrInputManifest.ApplicationKey + "_", StringComparison.Ordinal))
                { content = ReadRevisionBytes(savedBinding) ?? throw new InvalidDataException("Binding file capacity exceeded."); }
                else
                {
                    using JsonDocument? document = ReadSavedBinding(savedBinding, out content);
                    if (document is null || !TryGetControllerType(document.RootElement, out _)) { continue; }
                }
                revision.AppendData(Encoding.UTF8.GetBytes(fileName));
                revision.AppendData(content);
            }
        }

        return Convert.ToHexString(revision.GetHashAndReset());
    }

    private static byte[]? ReadRevisionBytes(string path)
    {
        if (new FileInfo(path).Length > 1_048_576) { return null; }
        return File.ReadAllBytes(path);
    }

    private static (string Path, OpenVrBindingProfileSource Source) SelectBinding(
        string controllerType,
        string savedBinding,
        string cachedBinding,
        string packagedBinding)
    {
        if (IsValidBinding(savedBinding, controllerType)) { return (savedBinding, OpenVrBindingProfileSource.SavedUser); }

        if (IsValidBinding(cachedBinding, controllerType))
        {
            return (cachedBinding, OpenVrBindingProfileSource.CachedUser);
        }

        if (!IsValidBinding(packagedBinding, controllerType))
        {
            throw new InvalidDataException($"开发默认绑定无效：{controllerType}");
        }

        return (packagedBinding, OpenVrBindingProfileSource.PackagedDefault);
    }

    private static bool IsValidBinding(string path, string controllerType)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            return IsValidBinding(document.RootElement, controllerType);
        }
        catch (JsonException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool HasRequiredBindings(JsonElement root)
    {
        HashSet<string> outputs = new(StringComparer.OrdinalIgnoreCase);
        CollectOutputs(root, outputs);
        return outputs.Contains("/actions/keys/in/primary") && outputs.Contains("/actions/holds/in/primary") &&
            _requiredActionOutputs.All(outputs.Contains) && !ContainsMixedRoleSource(root);
    }

    private static void CollectOutputs(JsonElement element, ISet<string> outputs)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, "output", StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.String)
                {
                    string? output = property.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(output))
                    {
                        outputs.Add(output);
                    }
                }

                CollectOutputs(property.Value, outputs);
            }

            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                CollectOutputs(child, outputs);
            }
        }
    }

    private static bool ContainsMixedRoleSource(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("path", out JsonElement path) &&
                path.ValueKind == JsonValueKind.String)
            {
                HashSet<string> outputs = new(StringComparer.OrdinalIgnoreCase);
                CollectOutputs(element, outputs);
                if (outputs.Any(IsPhoneAction) && outputs.Any(IsPlayspaceAction))
                {
                    return true;
                }
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (ContainsMixedRoleSource(property.Value))
                {
                    return true;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                if (ContainsMixedRoleSource(child))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryGetString(
        JsonElement element,
        string propertyName,
        out string? value)
    {
        value = null;
        return element.TryGetProperty(propertyName, out JsonElement property) &&
            property.ValueKind == JsonValueKind.String &&
            (value = property.GetString()) is not null;
    }

    private static JsonObject LoadObject(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("SteamVR 动作清单未随程序发布", path);
        }

        return JsonNode.Parse(File.ReadAllText(path))?.AsObject() ??
            throw new InvalidDataException("SteamVR 动作清单不是有效的 JSON 对象");
    }

    internal static bool IsCompleteSavedBinding(string path)
    {
        using JsonDocument? document = ReadSavedBinding(path, out _);
        return document is not null && IsValidBinding(document.RootElement);
    }

    internal static bool IsValidBinding(JsonElement root, string? expectedType = null) =>
        TryGetControllerType(root, out string actual) && (expectedType is null || actual == expectedType) && HasRequiredBindings(root);

    private static bool TryGetControllerType(JsonElement root, out string controllerType)
    {
        controllerType = string.Empty;
        if (root.ValueKind != JsonValueKind.Object || !TryGetString(root, "app_key", out string? applicationKey) ||
            applicationKey != OpenVrInputManifest.ApplicationKey || !TryGetString(root, "controller_type", out string? type) ||
            string.IsNullOrWhiteSpace(type)) { return false; }
        controllerType = type;
        return true;
    }

    private static JsonDocument? ReadSavedBinding(string path, out byte[] content)
    {
        content = [];
        try
        {
            if (ReadRevisionBytes(path) is not { } data) { return null; }
            content = data;
            using MemoryStream bytes = new(content, writable: false);
            using StreamReader reader = new(bytes, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return JsonDocument.Parse(reader.ReadToEnd());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void WriteRuntimeBinding(
        string source,
        string destination,
        string? fallbackPath)
    {
        JsonNode binding = JsonNode.Parse(File.ReadAllText(source)) ??
            throw new InvalidDataException("SteamVR 手柄绑定不是有效 JSON");
        JsonNode? fallback = fallbackPath is null ? null :
            fallbackPath == source ? binding.DeepClone() : JsonNode.Parse(File.ReadAllText(fallbackPath));
        PreparePhysicalInputs(binding);
        OpenVrInputCaptureBindings.Add(binding, OpenVrControllerHand.Left, fallback);
        OpenVrInputCaptureBindings.Add(binding, OpenVrControllerHand.Right, fallback);
        AtomicWrite(destination, binding.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
        }));
    }

    internal static JsonNode PrepareGuideBinding(string json)
    {
        JsonNode binding = JsonNode.Parse(json) ?? throw new InvalidDataException("Invalid binding JSON.");
        PreparePhysicalInputs(binding);
        return binding;
    }

    private static void PreparePhysicalInputs(JsonNode binding)
    {
        if (binding["bindings"]?[_mainActionSetPath] is JsonObject main)
        {
            if (main["poses"] is JsonArray poses) { MirrorFixedSources(poses, true); }
            if (main["sources"] is JsonArray sources) { MirrorFixedSources(sources, false); }
        }
        // The main set remains the hardware template shown by the advanced editor.
        // Activate only fixed contacts while pointing, so a semantic button in
        // the template cannot compete with its physical press/hold actions.
        if (binding["bindings"] is JsonObject sets && sets[_mainActionSetPath]?["sources"] is JsonArray controls)
        {
            JsonArray contacts = [];
            foreach (JsonObject control in controls.OfType<JsonObject>())
            {
                JsonObject contact = (JsonObject)control.DeepClone();
                if (contact["inputs"] is not JsonObject slots) { continue; }
                for (int index = slots.Count - 1; index >= 0; index--)
                {
                    JsonNode? input = slots.GetAt(index).Value;
                    string? fixedAction = input?["output"]?.GetValue<string>()?.ToLowerInvariant() switch
                    {
                        "/actions/main/in/phoneoverlaytouch" => "touch",
                        "/actions/main/in/phoneoverlaygrab" => "grab",
                        "/actions/main/in/phoneoverlayscale" => "scale",
                        _ => null,
                    };
                    if (fixedAction is null) { slots.RemoveAt(index); }
                    else { input!["output"] = "/actions/phonecontact/in/" + fixedAction; }
                }
                if (slots.Count > 0) { contacts.Add(contact); }
            }
            sets["/actions/phonecontact"] = new JsonObject { ["sources"] = contacts };
        }
        MigratePhoneButtonActions(binding);
    }

    private static void MirrorFixedSources(JsonArray entries, bool poses)
    {
        JsonObject[] leftSources = entries.OfType<JsonObject>().Where(source =>
            source["path"]?.GetValue<string>().StartsWith("/user/hand/left/", StringComparison.Ordinal) == true).ToArray();
        HashSet<string> leftOutputs = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonObject source in leftSources)
        {
            if (poses && source["output"] is JsonValue pose) { leftOutputs.Add(pose.GetValue<string>()); }
            if (source["inputs"] is not JsonObject slots) { continue; }
            foreach (var slot in slots)
            {
                if (slot.Value?["output"] is JsonValue output) { leftOutputs.Add(output.GetValue<string>()); }
            }
        }
        foreach (JsonObject entry in entries.OfType<JsonObject>().ToArray())
        {
            string? path = entry["path"]?.GetValue<string>();
            if (path is null || !path.StartsWith("/user/hand/right/", StringComparison.Ordinal)) { continue; }
            JsonObject copy = (JsonObject)entry.DeepClone();
            copy["path"] = path.Replace("/user/hand/right/", "/user/hand/left/", StringComparison.Ordinal);
            if (poses && copy["output"] is JsonValue pose && leftOutputs.Contains(pose.GetValue<string>())) { continue; }
            if (!poses)
            {
                if (copy["inputs"] is not JsonObject inputs) { continue; }
                for (int index = 0; index < inputs.Count;)
                {
                    (string slot, JsonNode? input) = inputs.GetAt(index);
                    string? output = input?["output"]?.GetValue<string>()?.ToLowerInvariant();
                    // Older preparations may already contain an exact right-hand
                    // mirror beside a left-hand edit. Discard only the redundant
                    // mirrored slot, preserving other inputs on the same source.
                    if (output is not null && leftOutputs.Contains(output))
                    {
                        RemoveRedundantMirror(entries, leftSources, copy, slot, output);
                        inputs.RemoveAt(index);
                        continue;
                    }
                    if (output is not ("/actions/main/in/phoneoverlaytouch" or "/actions/main/in/phoneoverlaygrab" or "/actions/main/in/phoneoverlayscale"))
                    { inputs.RemoveAt(index); }
                    else { index++; }
                }
                if (inputs.Count == 0) { continue; }
            }
            if (!entries.Any(item => JsonNode.DeepEquals(item, copy))) { entries.Add(copy); }
        }
    }

    private static void RemoveRedundantMirror(JsonArray entries, JsonObject[] leftSources, JsonObject mirror, string slot, string output)
    {
        var sameSlot = leftSources.Where(source => source.Parent == entries &&
            JsonNode.DeepEquals(source["path"], mirror["path"]) && JsonNode.DeepEquals(source["mode"], mirror["mode"]) &&
            string.Equals(source["inputs"]?[slot]?["output"]?.GetValue<string>(), output, StringComparison.OrdinalIgnoreCase));
        if (!sameSlot.Any(source => !JsonNode.DeepEquals(source["parameters"], mirror["parameters"]))) { return; }
        foreach (JsonObject source in sameSlot.Where(source => JsonNode.DeepEquals(source["parameters"], mirror["parameters"])))
        {
            JsonObject inputs = source["inputs"]!.AsObject();
            inputs.Remove(slot);
            if (inputs.Count == 0) { entries.Remove(source); }
        }
    }

    private static void MigratePhoneButtonActions(JsonNode binding)
    {
        RewritePhoneButtonOutputPaths(binding);
        if (binding["bindings"] is not JsonObject actionSets)
        {
            return;
        }

        actionSets.Remove(_pointerActionSetPath);
        actionSets.Remove(_phoneButtonStateActionSetPath);
        if (actionSets[_legacyPhoneButtonActionSetPath] is JsonObject legacyActionSet &&
            legacyActionSet["sources"] is JsonArray legacySources &&
            actionSets[_mainActionSetPath] is JsonObject mainActionSet &&
            mainActionSet["sources"] is JsonArray mainSources)
        {
            foreach (JsonNode? source in legacySources)
            {
                if (source is not null)
                {
                    mainSources.Add(source.DeepClone());
                }
            }
        }

        actionSets.Remove(_legacyPhoneButtonActionSetPath);
        WritePointerBinding(actionSets);
        WritePhoneInputStateBindings(actionSets);
    }

    private static void WritePointerBinding(JsonObject actionSets)
    {
        JsonArray pointerPoses = [];
        if (actionSets[_mainActionSetPath] is JsonObject mainActionSet &&
            mainActionSet["poses"] is JsonArray mainPoses)
        {
            foreach (JsonNode? item in mainPoses)
            {
                if (item is not JsonObject pose ||
                    pose["output"] is not JsonValue outputValue ||
                    !outputValue.TryGetValue(out string? output) ||
                    !string.Equals(
                        output,
                        "/actions/main/in/phonepointerpose",
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                JsonObject pointerPose = (JsonObject)pose.DeepClone();
                pointerPose["output"] = _phonePointerActionPath;
                pointerPoses.Add(pointerPose);
            }
        }

        JsonArray dismissSources = [];
        JsonArray recallSources = [];
        if (actionSets[_mainActionSetPath]?["sources"] is JsonArray sources)
        {
            foreach (JsonNode? source in sources)
            {
                if (source?["inputs"] is not JsonObject inputs) { continue; }
                JsonObject dismissInputs = [];
                JsonObject recallInputs = [];
                foreach ((string slot, JsonNode? input) in inputs)
                {
                    if (string.Equals(input?["output"]?.GetValue<string>(), "/actions/main/in/phoneoverlaytouch", StringComparison.OrdinalIgnoreCase))
                    {
                        dismissInputs[slot] = new JsonObject { ["output"] = "/actions/pointer/in/menudismiss" };
                    }
                    else if (string.Equals(input?["output"]?.GetValue<string>(), "/actions/main/in/phonescreenshot", StringComparison.OrdinalIgnoreCase))
                    {
                        recallInputs["long"] = new JsonObject { ["output"] = "/actions/phonerecall/in/recallmenu" };
                    }
                }
                if (recallInputs.Count > 0)
                {
                    JsonNode recall = source!.DeepClone();
                    recall["inputs"] = recallInputs;
                    // Use SteamVR's native hold feedback. Only its documented
                    // hold delay owns timing; do not layer an application timer
                    // or the compositor-specific long_press_expiry parameter.
                    recall["mode"] = "button";
                    JsonObject parameters = recall["parameters"] as JsonObject ?? new JsonObject();
                    if (recall["parameters"] is not JsonObject) { recall["parameters"] = parameters; }
                    parameters.Remove("double_press_delay");
                    parameters.Remove("long_press_expiry");
                    parameters["long_press_delay"] = 1;
                    recallSources.Add(recall);
                }
                if (dismissInputs.Count == 0) { continue; }
                JsonNode copy = source!.DeepClone();
                copy["inputs"] = dismissInputs;
                dismissSources.Add(copy);
            }
        }
        actionSets[_pointerActionSetPath] = new JsonObject { ["poses"] = pointerPoses, ["sources"] = dismissSources };
        actionSets["/actions/phonerecall"] = new JsonObject { ["sources"] = recallSources };
    }

    private static void WritePhoneInputStateBindings(JsonObject actionSets)
    {
        JsonArray stateSources = [];
        if (actionSets[_mainActionSetPath] is JsonObject mainActionSet &&
            mainActionSet["sources"] is JsonArray mainSources)
        {
            foreach (JsonNode? item in mainSources)
            {
                if (item is not JsonObject source || source["path"] is null || source["inputs"] is not JsonObject inputs)
                {
                    continue;
                }

                JsonObject observedInputs = [];
                foreach ((string slot, JsonNode? input) in inputs)
                {
                    if (input is not JsonObject mapping || mapping["output"] is not JsonValue value ||
                        !value.TryGetValue(out string? output) || output is null || !IsGatedPhoneInputAction(output)) { continue; }
                    // A released click does not prove that a touch is released.
                    // Preserve touch explicitly; keep the existing immediate-click
                    // observer for other slots, including long/double gestures.
                    string physicalSlot = slot == "touch" ? "touch" : "click";
                    observedInputs[physicalSlot] = new JsonObject { ["output"] = _phoneButtonStateActionPath };
                }
                if (observedInputs.Count == 0)
                {
                    continue;
                }

                JsonObject stateSource = (JsonObject)source.DeepClone();
                stateSource["inputs"] = observedInputs;
                OpenVrBindingParameterPolicy.KeepSamplingParameters(stateSource);

                stateSources.Add(stateSource);
            }
        }

        actionSets[_phoneButtonStateActionSetPath] = new JsonObject
        {
            ["sources"] = stateSources,
        };
    }

    private static void RewritePhoneButtonOutputPaths(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            for (int index = 0; index < obj.Count; index++)
            {
                (string key, JsonNode? value) = obj.GetAt(index);
                if (string.Equals(key, "output", StringComparison.OrdinalIgnoreCase) &&
                    value is JsonValue outputValue &&
                    outputValue.TryGetValue(out string? output) &&
                    TryMapPhoneButtonAction(output, out string mapped))
                {
                    obj.SetAt(index, mapped);
                    continue;
                }

                RewritePhoneButtonOutputPaths(value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                RewritePhoneButtonOutputPaths(item);
            }
        }
    }

    private static bool TryMapPhoneButtonAction(string? output, out string mapped)
    {
        const string legacyPrefix = "/actions/phonebuttons/in/phone";
        if (output is not null &&
            output.StartsWith(legacyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string suffix = output[legacyPrefix.Length..].ToLowerInvariant();
            if (suffix is "back" or "home" or "recents" or "controlpanel" or "screenshot")
            {
                mapped = $"/actions/main/in/phone{suffix}";
                return true;
            }
        }

        mapped = string.Empty;
        return false;
    }

    private static bool IsPhoneAction(string output) =>
        output.StartsWith("/actions/main/in/phone", StringComparison.OrdinalIgnoreCase) ||
        output.StartsWith("/actions/phonebuttons/in/phone", StringComparison.OrdinalIgnoreCase) ||
        output.StartsWith("/actions/phonebuttonstate/in/", StringComparison.OrdinalIgnoreCase) ||
        output.StartsWith("/actions/phonerecall/in/", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/pointer/in/menudismiss", StringComparison.OrdinalIgnoreCase) ||
        output.StartsWith("/actions/pointer/in/phone", StringComparison.OrdinalIgnoreCase);

    private static bool IsGatedPhoneInputAction(string output) =>
        output.Equals("/actions/main/in/phoneback", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/main/in/phonehome", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/main/in/phonerecents", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/main/in/phonecontrolpanel", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/main/in/phonescreenshot", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/main/in/phoneoverlaytouch", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/main/in/phoneoverlaygrab", StringComparison.OrdinalIgnoreCase);

    private static bool IsPlayspaceAction(string output) =>
        output.EndsWith("spacedrag", StringComparison.OrdinalIgnoreCase) ||
        output.Equals("/actions/main/in/resetoffsets", StringComparison.OrdinalIgnoreCase);

    private static string ResolvePackagedBinding(string baseDirectory, string bindingUrl)
    {
        string normalized = bindingUrl.Replace('/', Path.DirectorySeparatorChar);
        string resolved = Path.GetFullPath(Path.Combine(baseDirectory, normalized));
        string prefix = Path.GetFullPath(baseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("SteamVR 默认绑定路径越出程序目录");
        }

        return resolved;
    }

    private static void EnsureSafeControllerType(string controllerType)
    {
        if (controllerType.Length == 0 || controllerType.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '-'))
        {
            throw new InvalidDataException("SteamVR 手柄类型包含无效字符");
        }
    }

    private static void AtomicCopy(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + ".new";
        File.Copy(source, temporary, true);
        File.Move(temporary, destination, true);
    }

    private static void AtomicWrite(string destination, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + ".new";
        File.WriteAllText(temporary, content);
        File.Move(temporary, destination, true);
    }
}
