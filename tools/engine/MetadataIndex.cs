using System.Collections.Immutable;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

// Never load game assemblies into the CLR. Cache symbol names and call sites only.
internal sealed class MetadataIndex(MetadataReader metadata)
{
    private static readonly Dictionary<ushort, OpCode> Opcodes = typeof(OpCodes).GetFields()
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(op => (ushort)op.Value);

    private string Name(EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition:
                var type = metadata.GetTypeDefinition((TypeDefinitionHandle)handle);
                return Qualify(type.GetDeclaringType(), type.Namespace, type.Name);
            case HandleKind.TypeReference:
                var reference = metadata.GetTypeReference((TypeReferenceHandle)handle);
                return Qualify(reference.ResolutionScope, reference.Namespace, reference.Name);
            case HandleKind.TypeSpecification:
                // Calls to generic containers use the open owner's name.
                var signature = metadata.GetBlobReader(metadata.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
                var kind = signature.ReadSignatureTypeCode();
                if (kind == SignatureTypeCode.GenericTypeInstance)
                    kind = signature.ReadSignatureTypeCode();
                return kind == SignatureTypeCode.TypeHandle ? Name(signature.ReadTypeHandle()) : "<" + kind + ">";
            case HandleKind.MethodDefinition:
                var method = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
                return Name(method.GetDeclaringType()) + "::" + metadata.GetString(method.Name);
            case HandleKind.MemberReference:
                var member = metadata.GetMemberReference((MemberReferenceHandle)handle);
                return Name(member.Parent) + "::" + metadata.GetString(member.Name);
            default:
                return "<" + handle.Kind + ">";
        }
    }

    private string Qualify(EntityHandle owner, StringHandle ns, StringHandle name) =>
        (owner.Kind is HandleKind.TypeDefinition or HandleKind.TypeReference && !owner.IsNil
            ? Name(owner) + "+" : ns.IsNil ? "" : metadata.GetString(ns) + ".") + metadata.GetString(name);

    public IEnumerable<string> Shape(Func<string, bool> match)
    {
        var signatures = new Signatures(this);
        string TypeName(EntityHandle handle) => handle.Kind == HandleKind.TypeSpecification
            ? metadata.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(signatures, null)
            : Name(handle);

        foreach (var h in metadata.TypeDefinitions)
        {
            var name = Name(h);
            if (!match(name)) continue;
            var type = metadata.GetTypeDefinition(h);
            yield return $"0x{MetadataTokens.GetToken(h):X8} {name}";
            if (!type.BaseType.IsNil)
                yield return $"  base {TypeName(type.BaseType)}";
            foreach (var entry in type.GetInterfaceImplementations())
                yield return $"  interface {TypeName(metadata.GetInterfaceImplementation(entry).Interface)}";
            foreach (var field in type.GetFields())
            {
                var f = metadata.GetFieldDefinition(field);
                var scope = (f.Attributes & System.Reflection.FieldAttributes.Static) == 0 ? "" : "static ";
                yield return $"  {scope}field {metadata.GetString(f.Name)} : {f.DecodeSignature(signatures, null)}";
            }
        }
    }

    private sealed class Signatures(MetadataIndex owner) : ISignatureTypeProvider<string, object?>
    {
        public string GetArrayType(string element, ArrayShape shape) => element + "[" + new string(',', shape.Rank - 1) + "]";
        public string GetByReferenceType(string element) => element + "&";
        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
        public string GetGenericInstantiation(string type, ImmutableArray<string> arguments) =>
            type + "<" + string.Join(", ", arguments) + ">";
        public string GetGenericMethodParameter(object? context, int index) => "!!" + index;
        public string GetGenericTypeParameter(object? context, int index) => "!" + index;
        public string GetModifiedType(string modifier, string type, bool required) => type;
        public string GetPinnedType(string element) => element;
        public string GetPointerType(string element) => element + "*";
        public string GetPrimitiveType(PrimitiveTypeCode code) => code.ToString();
        public string GetSZArrayType(string element) => element + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle h, byte kind) => owner.Name(h);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle h, byte kind) => owner.Name(h);
        public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle h, byte kind) =>
            reader.GetTypeSpecification(h).DecodeSignature(this, context);
    }

    public void Write(PEReader pe, BinaryWriter output)
    {
        output.Write(metadata.TypeDefinitions.Count);
        foreach (var type in metadata.TypeDefinitions)
            output.Write(Name(type));

        var methods = metadata.MethodDefinitions.ToDictionary(h => MetadataTokens.GetToken(h), h => Name(h));
        var edges = new List<Call>();
        foreach (var h in metadata.MethodDefinitions)
        {
            var method = metadata.GetMethodDefinition(h);
            if (method.RelativeVirtualAddress == 0)
                continue;
            var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
            while (il.RemainingBytes > 0)
            {
                int offset = il.Offset;
                var first = il.ReadByte();
                var op = Opcodes[first == 0xfe ? (ushort)(0xfe00 | il.ReadByte()) : first];
                if (op.OperandType == OperandType.InlineMethod)
                {
                    var target = MetadataTokens.EntityHandle(il.ReadInt32());
                    if (target.Kind == HandleKind.MethodSpecification)
                        target = metadata.GetMethodSpecification((MethodSpecificationHandle)target).Method;
                    var id = MetadataTokens.GetToken(target);
                    if (!methods.ContainsKey(id))
                        methods.Add(id, Name(target));
                    edges.Add(new Call(MetadataTokens.GetToken(h), id, offset, (ushort)op.Value));
                    continue;
                }

                var size = op.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => checked(il.ReadInt32() * 4),
                    _ => 4
                };
                il.Offset += size;
            }
        }
        output.Write(methods.Count);
        foreach (var (key, name) in methods)
        {
            output.Write(key);
            output.Write(name);
        }
        output.Write(edges.Count);
        foreach (var edge in edges)
        {
            output.Write(edge.Caller);
            output.Write(edge.Callee);
            output.Write(edge.Offset);
            output.Write(edge.Op);
        }
    }

    internal readonly record struct Call(int Caller, int Callee, int Offset, ushort Op)
    {
        internal string Opcode => Opcodes[Op].Name!;
        internal static Call Read(BinaryReader input) =>
            new(input.ReadInt32(), input.ReadInt32(), input.ReadInt32(), input.ReadUInt16());
    }
}
