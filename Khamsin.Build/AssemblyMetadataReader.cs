using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Khamsin.Build;

/// <summary>
/// Reads Khamsin manifests and component usage from compiled metadata. Component usage comes from
/// <c>RenderTreeBuilder.OpenComponent&lt;T&gt;</c> calls, not from IL string literals.
/// </summary>
internal static class AssemblyMetadataReader
{
    private const string ManifestAttributeName = "Khamsin.KhamsinManifestAttribute";
    private const string ConfigAttributeName = "Khamsin.KhamsinConfigAttribute";
    private const string RenderTreeBuilderName = "Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder";

    private static readonly Lazy<Dictionary<ushort, OpCodeInfo>> OpCodeTable = new(BuildOpCodeTable);

    internal static AssemblyScanResult Scan(string path, bool scanUsage)
    {
        var result = new AssemblyScanResult();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var peReader = new PEReader(stream);
        if (!peReader.HasMetadata)
            return result;

        var reader = peReader.GetMetadataReader();
        ReadAssemblyAttributes(reader, result);
        var khamsinRelated = IsKhamsinRelated(reader, result.AssemblyName);

        foreach (var typeHandle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(typeHandle);
            foreach (var attributeHandle in type.GetCustomAttributes())
            {
                var manifest = ReadManifest(reader, attributeHandle);
                if (manifest is null)
                    continue;

                var typeName = TypeNames.FromDefinition(reader, typeHandle);
                if (result.Manifests.TryGetValue(typeName, out var existing))
                {
                    var uses = new List<string>(existing.Uses);
                    
                    uses.AddRange(manifest.Uses.Where(use => !uses.Contains(use)));

                    result.Manifests[typeName] = new ManifestInfo($"{existing.Classes} {manifest.Classes}", uses);
                }
                else
                {
                    result.Manifests[typeName] = manifest;
                }
            }

            if (scanUsage && khamsinRelated)
            {
                var usages = new HashSet<string>(StringComparer.Ordinal);
                ScanTypeUsage(peReader, reader, type, usages);
                if (usages.Count > 0)
                {
                    var typeName = TypeNames.FromDefinition(reader, typeHandle);
                    if (result.TypeUsages.TryGetValue(typeName, out var existing))
                        existing.UnionWith(usages);
                    else
                        result.TypeUsages.Add(typeName, usages);

                    result.UsedComponents.UnionWith(usages);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// IL usage scanning is only useful for assemblies that carry Khamsin manifests; skipping
    /// everything else keeps scanning <c>ReferenceCopyLocalPaths</c> inexpensive.
    /// </summary>
    private static bool IsKhamsinRelated(MetadataReader reader, string assemblyName)
    {
        if (assemblyName.StartsWith("Khamsin", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var handle in reader.AssemblyReferences)
        {
            var name = reader.GetString(reader.GetAssemblyReference(handle).Name);
            if (name.StartsWith("Khamsin", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static void ReadAssemblyAttributes(MetadataReader reader, AssemblyScanResult result)
    {
        var assembly = reader.GetAssemblyDefinition();
        var assemblyName = reader.GetString(assembly.Name);
        result.AssemblyName = assemblyName;
        foreach (var handle in assembly.GetCustomAttributes())
        {
            var manifest = ReadManifest(reader, handle);
            if (manifest is not null)
            {
                result.AssemblyManifests.Add(manifest);
                continue;
            }

            var (json, css, utilities) = ReadConfigJsonAndCss(reader, handle);
            if (json is not null)
                result.Configs.Add(new ConfigInfo(assemblyName, json, css, utilities));
        }
    }

    /// <summary>Reads the <c>Json</c>, <c>Css</c> and <c>Utilities</c> named arguments from a <c>KhamsinConfigAttribute</c> blob.</summary>
    private static (string? Json, string Css, string Utilities) ReadConfigJsonAndCss(MetadataReader reader, CustomAttributeHandle handle)
    {
        var css = string.Empty;
        var utilities = string.Empty;

        var attribute = reader.GetCustomAttribute(handle);
        var attributeType = TypeNames.FromAttributeType(reader, attribute);
        if (!string.Equals(attributeType, ConfigAttributeName, StringComparison.Ordinal))
            return (null, "", "");

        var blob = reader.GetBlobReader(attribute.Value);
        if (blob.Length < 4 || blob.ReadUInt16() != 0x0001)
            return (null, "", "");

        var namedCount = blob.ReadUInt16();
        for (var i = 0; i < namedCount; i++)
        {
            if (blob.RemainingBytes < 2)
                break;

            blob.ReadByte();
            var elementType = blob.ReadByte();
            var isArray = false;
            if (elementType == 0x1D)
            {
                isArray = true;
                elementType = blob.ReadByte();
            }

            var name = blob.ReadSerializedString();
            if (name is null)
                break;

            if (!isArray && elementType == 0x0E && string.Equals(name, "Json", StringComparison.Ordinal))
            {
                var json = blob.ReadSerializedString() ?? string.Empty;
                // Continue scanning for the Css and Utilities named arguments after Json; the
                // generator may emit any subset in any order.
                for (var j = i + 1; j < namedCount; j++)
                {
                    if (blob.RemainingBytes < 2) break;
                    blob.ReadByte();
                    var nextElementType = blob.ReadByte();
                    var nextIsArray = false;
                    if (nextElementType == 0x1D) { nextIsArray = true; nextElementType = blob.ReadByte(); }
                    var nextName = blob.ReadSerializedString();
                    if (nextName is null) break;
                    if (!nextIsArray && nextElementType == 0x0E && string.Equals(nextName, "Css", StringComparison.Ordinal))
                        css = blob.ReadSerializedString() ?? string.Empty;
                    else if (!nextIsArray && nextElementType == 0x0E && string.Equals(nextName, "Utilities", StringComparison.Ordinal))
                        utilities = blob.ReadSerializedString() ?? string.Empty;
                    else
                        SkipValue(blob, nextElementType, nextIsArray);
                }
                return (json, css, utilities);
            }

            SkipValue(blob, elementType, isArray);
        }

        return (null, "", "");
    }

    private static ManifestInfo? ReadManifest(MetadataReader reader, CustomAttributeHandle handle)
    {
        var attribute = reader.GetCustomAttribute(handle);
        var attributeType = TypeNames.FromAttributeType(reader, attribute);
        if (!string.Equals(attributeType, ManifestAttributeName, StringComparison.Ordinal))
            return null;

        var blob = reader.GetBlobReader(attribute.Value);

        if (blob.Length < 4 || blob.ReadUInt16() != 0x0001)
            return null;

        var namedCount = blob.ReadUInt16();
        var classes = string.Empty;
        var uses = new List<string>();

        for (var i = 0; i < namedCount; i++)
        {
            if (blob.RemainingBytes < 2)
                break;

            blob.ReadByte();
            var elementType = blob.ReadByte();
            var isArray = false;
            if (elementType == 0x1D)
            {
                isArray = true;
                elementType = blob.ReadByte();
            }

            var name = blob.ReadSerializedString();
            if (name is null)
                break;

            if (string.Equals(name, "Classes", StringComparison.Ordinal))
            {
                classes = blob.ReadSerializedString() ?? string.Empty;
            }
            else if (string.Equals(name, "Uses", StringComparison.Ordinal) && isArray && elementType == 0x50)
            {
                var count = blob.ReadUInt32();
                for (var u = 0u; u < count && blob.RemainingBytes > 0; u++)
                {
                    var typeName = TypeNames.CleanAttributeTypeName(blob.ReadSerializedString());
                    if (typeName != null) uses.Add(typeName);
                }
            }
            else
            {
                SkipValue(blob, elementType, isArray);
            }
        }

        return new ManifestInfo(classes, uses);
    }

    private static void SkipValue(BlobReader blob, byte elementType, bool isArray)
    {
        if (isArray)
        {
            var count = blob.ReadUInt32();
            for (var i = 0u; i < count && blob.RemainingBytes > 0; i++) 
                blob.ReadSerializedString();

            return;
        }

        if (elementType is 0x0E or 0x50) blob.ReadSerializedString();
    }

    private static void ScanTypeUsage(PEReader peReader, MetadataReader reader, TypeDefinition type, HashSet<string> used)
    {
        foreach (var method in type.GetMethods().Select(reader.GetMethodDefinition).Where(method => method.RelativeVirtualAddress != 0))
        {
            MethodBodyBlock body;
            try
            {
                body = peReader.GetMethodBody(method.RelativeVirtualAddress);
            }
            catch (BadImageFormatException)
            {
                continue;
            }

            ScanIl(reader, body.GetILContent(), used);
        }
    }

    private static void ScanIl(MetadataReader reader, ImmutableArray<byte> il, HashSet<string> used)
    {
        var offset = 0;
        while (offset < il.Length)
        {
            ushort code = il[offset++];
            if (code == 0xFE)
            {
                if (offset >= il.Length)
                    return;

                code = (ushort)(0xFE00 | il[offset++]);
            }

            if (!OpCodeTable.Value.TryGetValue(code, out var info))
                return;

            if (info is { OperandType: OperandType.InlineMethod, Name: "call" or "callvirt" or "newobj" })
            {
                if (offset + 4 > il.Length)
                    return;

                var token = ReadInt32(il, offset);
                HandleMethodToken(reader, token, used);
            }

            if (info.OperandType == OperandType.InlineSwitch)
            {
                if (offset + 4 > il.Length)
                    return;

                var count = (uint)ReadInt32(il, offset);
                offset += 4;
                offset += (int)count * 4;
                continue;
            }

            offset += OperandSize(info.OperandType);
            if (offset > il.Length)
                return;
        }
    }

    private static void HandleMethodToken(MetadataReader reader, int token, HashSet<string> used)
    {
        EntityHandle handle;
        try
        {
            handle = MetadataTokens.EntityHandle(token);
        }
        catch (ArgumentException)
        {
            return;
        }

        if (handle.Kind is not HandleKind.MethodSpecification)
            return;

        MethodSpecification specification;
        try
        {
            specification = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
        }
        catch (BadImageFormatException)
        {
            return;
        }

        var methodName = TypeNames.GetMethodName(reader, specification.Method);
        if (!string.Equals(methodName, "OpenComponent", StringComparison.Ordinal))
            return;

        var parentType = TypeNames.GetMethodParentTypeName(reader, specification.Method);
        if (!string.Equals(parentType, RenderTreeBuilderName, StringComparison.Ordinal))
            return;

        ImmutableArray<string> arguments;
        try
        {
            arguments = specification.DecodeSignature(new ComponentTypeProvider(), null);
        }
        catch (BadImageFormatException)
        {
            return;
        }

        if (arguments.Length == 0)
            return;

        var component = TypeNames.ToDefinitionName(arguments[0]);
        if (component.Length > 0) used.Add(component);
    }

    private static int ReadInt32(ImmutableArray<byte> bytes, int offset)
        => bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16) | (bytes[offset + 3] << 24);

    private static int OperandSize(OperandType type) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.ShortInlineR => 4,
        _ => 4,
    };

    private static Dictionary<ushort, OpCodeInfo> BuildOpCodeTable()
    {
        var table = new Dictionary<ushort, OpCodeInfo>();
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.FieldType != typeof(OpCode))
                continue;

            var opCode = (OpCode)field.GetValue(null)!;
            var key = unchecked((ushort)opCode.Value);
            table[key] = new OpCodeInfo(opCode.Name ?? field.Name, opCode.OperandType);
        }

        return table;
    }

    private readonly record struct OpCodeInfo(string Name, OperandType OperandType);
}

/// <summary>Resolves metadata type names and method parents.</summary>
internal static class TypeNames
{
    internal static string FromDefinition(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = reader.GetString(type.Name);
        var declaring = type.GetDeclaringType();
        if (!declaring.IsNil)
            return $"{FromDefinition(reader, declaring)}+{name}";

        var ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : $"{ns}.{name}";
    }

    internal static string FromReference(MetadataReader reader, TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        var name = reader.GetString(type.Name);
        var scope = type.ResolutionScope;
        if (scope.Kind is HandleKind.TypeReference)
            return $"{FromReference(reader, (TypeReferenceHandle)scope)}+{name}";

        var ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : $"{ns}.{name}";
    }

    internal static string FromEntity(MetadataReader reader, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition:
                return FromDefinition(reader, (TypeDefinitionHandle)handle);
            case HandleKind.TypeReference:
                return FromReference(reader, (TypeReferenceHandle)handle);
            case HandleKind.TypeSpecification:
                try
                {
                    var specification = reader.GetTypeSpecification((TypeSpecificationHandle)handle);
                    return specification.DecodeSignature(new ComponentTypeProvider(), null);
                }
                catch (BadImageFormatException)
                {
                    return string.Empty;
                }

            default:
                return string.Empty;
        }
    }

    internal static string FromAttributeType(MetadataReader reader, CustomAttribute attribute)
    {
        var constructor = attribute.Constructor;
        return constructor.Kind switch
        {
            HandleKind.MemberReference => FromEntity(reader,
                reader.GetMemberReference((MemberReferenceHandle)constructor).Parent),
            HandleKind.MethodDefinition => FromDefinition(reader,
                reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType()),
            _ => string.Empty
        };
    }

    internal static string GetMethodName(MetadataReader reader, EntityHandle handle) =>
        handle.Kind switch
        {
            HandleKind.MemberReference => reader.GetString(
                reader.GetMemberReference((MemberReferenceHandle)handle).Name),
            HandleKind.MethodDefinition => reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)handle)
                .Name),
            _ => string.Empty
        };

    internal static string GetMethodParentTypeName(MetadataReader reader, EntityHandle handle) =>
        handle.Kind switch
        {
            HandleKind.MemberReference => FromEntity(reader, reader.GetMemberReference((MemberReferenceHandle)handle).Parent),
            HandleKind.MethodDefinition => FromDefinition(reader, reader.GetMethodDefinition((MethodDefinitionHandle)handle).GetDeclaringType()),
            _ => string.Empty
        };

    /// <summary>
    /// Normalizes an attribute or signature type name to its metadata definition name. Closed
    /// generics become their <c>`N</c> definitions (<c>Foo&lt;Bar&gt;</c> and
    /// <c>Foo`1[[Bar, ...]]</c> both become <c>Foo`1</c>), and assembly qualification is removed.
    /// </summary>
    internal static string ToDefinitionName(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var name = value.Trim();
        if (name.StartsWith("global::", StringComparison.Ordinal)) name = name[8..];

        var end = 0;
        while (end < name.Length && name[end] is not (',' or '[' or '<')) end++;

        var core = name[..end].Trim();
        if (core.Length == 0)
            return string.Empty;

        // Signature-style names (Foo<Bar>) do not carry the metadata arity suffix.
        if (end < name.Length && name[end] == '<' && core.IndexOf('`') < 0)
            core += "`" + CountGenericArguments(name, end + 1);

        return core;
    }

    /// <summary>
    /// Removes the generic arity suffix from the final segment, turning <c>Foo`2</c> into
    /// <c>Foo</c>. Older Khamsin generators emitted manifests on non-generic stubs, so traversal
    /// falls back to this name when it cannot find the real generic definition.
    /// </summary>
    internal static string StripGenericArity(string name)
    {
        var start = name.LastIndexOf('+') + 1;
        var tick = name.IndexOf('`', start);
        return tick < 0 ? name : name[..tick];
    }

    private static int CountGenericArguments(string name, int start)
    {
        var depth = 1;
        var count = 1;
        for (var i = start; i < name.Length; i++)
        {
            switch (name[i])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    if (depth == 0) return count;
                    break;
                case ',' when depth == 1:
                    count++;
                    break;
            }
        }

        return count;
    }

    internal static string? CleanAttributeTypeName(string? value)
    {
        var name = ToDefinitionName(value);
        return name.Length == 0 ? null : name;
    }
}

/// <summary>Decodes signature blobs into readable metadata type names.</summary>
internal sealed class ComponentTypeProvider : ISignatureTypeProvider<string, object?>
{
    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        => TypeNames.FromDefinition(reader, handle);

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        => TypeNames.FromReference(reader, handle);

    public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

    public string GetSZArrayType(string elementType) => $"{elementType}[]";

    public string GetArrayType(string elementType, ArrayShape shape)
        => $"{elementType}[{new string(',', Math.Max(0, shape.Rank - 1))}]";

    public string GetByReferenceType(string elementType) => $"{elementType}&";

    public string GetPointerType(string elementType) => $"{elementType}*";

    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
    {
        var builder = new System.Text.StringBuilder(genericType);
        builder.Append('<');
        for (var i = 0; i < typeArguments.Length; i++)
        {
            if (i > 0) builder.Append(',');

            builder.Append(typeArguments[i]);
        }

        return builder.Append('>').ToString();
    }

    public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

    public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

    public string GetPinnedType(string elementType) => elementType;

    public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
}
