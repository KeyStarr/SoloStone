using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

// Plain-data object graphs between the game (Mono) and the AI helper (modern .NET). Both sides compile the same sources, so
// a type is named by its full name and an object is its instance fields. Collections travel by content, never by layout: the two
// runtimes store them differently. Anything with code in it (a delegate) is refused, and that opponent stays on the in-game AI.
internal static class HelperGraph
{
    private enum Kind : byte { Null, Reference, String, Primitive, Enum, Array, List, ReadOnly, Dictionary, Set, Pair, Object }
    private static readonly Type[] Generics = { typeof(List<>), typeof(Dictionary<,>), typeof(HashSet<>), typeof(ReadOnlyCollection<>), typeof(KeyValuePair<,>),
        typeof(Nullable<>), typeof(IReadOnlyList<>), typeof(IReadOnlyDictionary<,>), typeof(IEnumerable<>), typeof(IList<>), typeof(IDictionary<,>), typeof(IReadOnlyCollection<>) };
    private static readonly Type[] Primitives = { typeof(bool), typeof(byte), typeof(int), typeof(long), typeof(float), typeof(double), typeof(string), typeof(object) };
    private static readonly Assembly Own = typeof(HelperGraph).Assembly, Engine = typeof(SabberStoneCore.Model.Game).Assembly;
    private static readonly Dictionary<Type, FieldInfo[]> fields = new Dictionary<Type, FieldInfo[]>();

    internal static byte[] Write(object value)
    {
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream, Encoding.UTF8)) { new Writer(w).Value(value, "root"); w.Flush(); return stream.ToArray(); }
    }
    internal static void Write(BinaryWriter w, object value) => new Writer(w).Value(value, "root");
    internal static T Read<T>(byte[] data) { using (var r = new BinaryReader(new MemoryStream(data, false), Encoding.UTF8)) return Read<T>(r); }
    internal static T Read<T>(BinaryReader r) => (T)new Reader(r).Value();

    private static FieldInfo[] Fields(Type type)
    {
        lock (fields)
        {
            if (fields.TryGetValue(type, out var known)) return known;
            var all = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                all.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
            return fields[type] = all.OrderBy(f => f.DeclaringType.FullName + "." + f.Name, StringComparer.Ordinal).ToArray();
        }
    }

    private sealed class Identity : IEqualityComparer<object>
    {
        bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
        int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
    }

    private sealed class Writer
    {
        private readonly BinaryWriter w;
        private readonly Dictionary<object, int> ids = new Dictionary<object, int>(new Identity());
        internal Writer(BinaryWriter w) { this.w = w; }

        private void Name(Type type)
        {
            if (type.IsArray) { w.Write("[]"); Name(type.GetElementType()); return; }
            if (type.IsGenericType)
            {
                var definition = type.GetGenericTypeDefinition();
                if (!Generics.Contains(definition)) throw new NotSupportedException("AI helper cannot send " + type);
                w.Write(definition.FullName);
                foreach (var argument in type.GetGenericArguments()) Name(argument);
                return;
            }
            w.Write(type.FullName);
        }

        internal void Value(object value, string path)
        {
            if (value == null) { w.Write((byte)Kind.Null); return; }
            var type = value.GetType();
            if (value is string text) { w.Write((byte)Kind.String); w.Write(text); return; }
            if (type.IsEnum) { w.Write((byte)Kind.Enum); Name(type); w.Write(Convert.ToInt64(value)); return; }
            if (type.IsPrimitive)
            {
                w.Write((byte)Kind.Primitive);
                switch (value)
                {
                    case bool v: w.Write((byte)0); w.Write(v); return;
                    case byte v: w.Write((byte)1); w.Write(v); return;
                    case int v: w.Write((byte)2); w.Write(v); return;
                    case long v: w.Write((byte)3); w.Write(v); return;
                    case float v: w.Write((byte)4); w.Write(v); return;
                    case double v: w.Write((byte)5); w.Write(v); return;
                }
                throw new NotSupportedException("AI helper cannot send " + type + " at " + path);
            }
            if (!type.IsValueType)
            {
                if (ids.TryGetValue(value, out int id)) { w.Write((byte)Kind.Reference); w.Write(id); return; }
                ids.Add(value, ids.Count);
            }
            if (type.IsArray)
            {
                var array = (Array)value;
                w.Write((byte)Kind.Array); Name(type.GetElementType()); w.Write(array.Length);
                foreach (var item in array) Value(item, path + "[]");
                return;
            }
            var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : null;
            if (definition == typeof(KeyValuePair<,>))
            {
                w.Write((byte)Kind.Pair); Name(type);
                Value(type.GetProperty("Key").GetValue(value, null), path + ".Key"); Value(type.GetProperty("Value").GetValue(value, null), path + ".Value");
                return;
            }
            if (definition == typeof(Dictionary<,>))
            {
                var map = (IDictionary)value;
                w.Write((byte)Kind.Dictionary); Name(type); w.Write(map.Count);
                foreach (DictionaryEntry pair in map) { Value(pair.Key, path + ".key"); Value(pair.Value, path + "[" + pair.Key + "]"); }
                return;
            }
            if (definition == typeof(List<>) || definition == typeof(ReadOnlyCollection<>) || definition == typeof(HashSet<>))
            {
                w.Write((byte)(definition == typeof(List<>) ? Kind.List : definition == typeof(HashSet<>) ? Kind.Set : Kind.ReadOnly));
                Name(type.GetGenericArguments()[0]);
                var items = ((IEnumerable)value).Cast<object>().ToArray(); w.Write(items.Length);
                foreach (var item in items) Value(item, path + "[]");
                return;
            }
            if (value is Delegate || type.Assembly != Own || type.IsGenericType) throw new NotSupportedException("AI helper cannot send " + type + " at " + path);
            w.Write((byte)Kind.Object); Name(type);
            foreach (var field in Fields(type)) Value(field.GetValue(value), path + "." + field.Name);
        }
    }

    private sealed class Reader
    {
        private readonly BinaryReader r;
        private readonly List<object> known = new List<object>();
        internal Reader(BinaryReader r) { this.r = r; }

        private Type Name()
        {
            string name = r.ReadString();
            if (name == "[]") return Name().MakeArrayType();
            var generic = Generics.FirstOrDefault(t => t.FullName == name);
            if (generic != null) return generic.MakeGenericType(generic.GetGenericArguments().Select(_ => Name()).ToArray());
            // Only this program's own types and the engine's enums can be named.
            return Primitives.FirstOrDefault(t => t.FullName == name) ?? Own.GetType(name) ?? Engine.GetType(name)
                ?? throw new SerializationException("Unknown AI helper type " + name);
        }

        internal object Value()
        {
            switch ((Kind)r.ReadByte())
            {
                case Kind.Null: return null;
                case Kind.Reference: return known[r.ReadInt32()];
                case Kind.String: return r.ReadString();
                case Kind.Enum: { var type = Name(); return Enum.ToObject(type, r.ReadInt64()); }
                case Kind.Primitive:
                    switch (r.ReadByte())
                    {
                        case 0: return r.ReadBoolean(); case 1: return r.ReadByte(); case 2: return r.ReadInt32();
                        case 3: return r.ReadInt64(); case 4: return r.ReadSingle(); case 5: return r.ReadDouble();
                    }
                    throw new SerializationException("Bad AI helper primitive.");
                case Kind.Array:
                {
                    var element = Name(); var array = Array.CreateInstance(element, r.ReadInt32()); known.Add(array);
                    for (int i = 0; i < array.Length; i++) array.SetValue(Value(), i);
                    return array;
                }
                case Kind.Pair:
                {
                    var type = Name(); var key = Value(); return Activator.CreateInstance(type, key, Value());
                }
                case Kind.Dictionary:
                {
                    var type = Name(); int count = r.ReadInt32();
                    var map = (IDictionary)(type.GetGenericArguments()[0] == typeof(string) ? Activator.CreateInstance(type, StringComparer.Ordinal) : Activator.CreateInstance(type));
                    known.Add(map);
                    for (int i = 0; i < count; i++) { var key = Value(); map.Add(key, Value()); }
                    return map;
                }
                case Kind.List: { int slot = Reserve(); var list = Items(out _); known[slot] = list; return list; }
                case Kind.ReadOnly:
                {
                    int slot = Reserve(); var list = Items(out var element);
                    return known[slot] = Activator.CreateInstance(typeof(ReadOnlyCollection<>).MakeGenericType(element), list);
                }
                case Kind.Set:
                {
                    int slot = Reserve(); var list = Items(out var element); var type = typeof(HashSet<>).MakeGenericType(element);
                    return known[slot] = element == typeof(string) ? new HashSet<string>((List<string>)list, StringComparer.Ordinal) : Activator.CreateInstance(type, list);
                }
                case Kind.Object:
                {
                    var type = Name();
                    if (type.Assembly != Own) throw new SerializationException("Unexpected AI helper object " + type);
#pragma warning disable SYSLIB0050
                    object value = FormatterServices.GetUninitializedObject(type);
#pragma warning restore SYSLIB0050
                    if (!type.IsValueType) known.Add(value);
                    foreach (var field in Fields(type)) field.SetValue(value, Value());
                    return value;
                }
            }
            throw new SerializationException("Bad AI helper value.");
        }
        private int Reserve() { known.Add(null); return known.Count - 1; }
        private IList Items(out Type element)
        {
            element = Name(); var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element)); int count = r.ReadInt32();
            for (int i = 0; i < count; i++) list.Add(Value());
            return list;
        }
    }
}
