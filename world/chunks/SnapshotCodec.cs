using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Terrain;

namespace Kinfield.Chunks;

// A versioned, field-based snapshot of the simulation, not the Godot scene.
// The declared fields determine the schema; the file cannot name arbitrary
// types, methods or constructors. Bump SaveVersion for schema changes.
internal sealed class SnapshotCodec(BinaryReader input, BinaryWriter output, int size, Action checkpoint, int version)
{
    private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);
    private readonly List<object> _objects = [null];
    private readonly Queue<(Type Type, object Value)> _pending = new();
    private readonly Dictionary<Type, FieldInfo[]> _fields = [];
    private FieldInfo[] _historicalFields;
    private readonly Dictionary<Type, Type[]> _variants = [];
    private readonly Dictionary<Type, Action<object>> _collections = [];
    private bool Reading => input != null;

    // Fill objects breadth-first: even a long ancestry chain never recurses.
    // Register shells first so cycles and shared agent/route references survive.
    internal T Transfer<T>(T root) where T : class
    {
        var result = (T)Value(typeof(T), root);
        int count = 0;
        while (_pending.TryDequeue(out var item))
        {
            if ((count++ & 255) == 0) checkpoint();
            if (item.Value is Array array) Elements(array);
            else if (item.Value is IEnumerable || IsHeap(item.Type)) Collection(item.Type, item.Value);
            else Fields(item.Type, item.Value);
        }
        return result;
    }

    private int Number(int n)
    {
        if (Reading) return input.ReadInt32();
        output.Write(n);
        return n;
    }

    private int Length(int n)
    {
        int length = Number(n);
        if ((uint)length > 4_194_304 || (Reading && length > input.BaseStream.Length - input.BaseStream.Position))
            throw new InvalidDataException("Invalid snapshot length.");
        return length;
    }

    private object Value(Type type, object value)
    {
        if (type == typeof(string))
        {
            if (Reading) return input.ReadBoolean() ? input.ReadString() : null;
            output.Write(value != null);
            if (value != null) output.Write((string)value);
            return value;
        }
        if (!type.IsValueType) return Reference(type, value);
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            if (Reading) return input.ReadBoolean() ? Value(underlying, null) : null;
            output.Write(value != null);
            if (value != null) Value(underlying, value);
            return value;
        }
        if (type.IsEnum)
        {
            if (Reading && version < 21 && type == typeof(HumanTrait))
            {
                input.ReadUInt32(); // Obsolete mask. Re-express after loading the complete graph.
                return HumanTrait.None;
            }
            var storage = Enum.GetUnderlyingType(type);
            if (Reading) return Enum.ToObject(type, Value(storage, null));
            Value(storage, Convert.ChangeType(value, storage));
            return value;
        }
        if (type.IsPrimitive)
        {
            if (Reading) return Type.GetTypeCode(type) switch
            {
                TypeCode.Boolean => input.ReadBoolean(), TypeCode.Byte => input.ReadByte(),
                TypeCode.Int16 => input.ReadInt16(), TypeCode.UInt16 => input.ReadUInt16(),
                TypeCode.Int32 => input.ReadInt32(), TypeCode.UInt32 => input.ReadUInt32(),
                TypeCode.Int64 => input.ReadInt64(), TypeCode.UInt64 => input.ReadUInt64(),
                TypeCode.Single => input.ReadSingle(), TypeCode.Double => input.ReadDouble(),
                _ => throw new NotSupportedException(type.ToString())
            };
            switch (value)
            {
                case bool n: output.Write(n); break;
                case byte n: output.Write(n); break;
                case short n: output.Write(n); break;
                case ushort n: output.Write(n); break;
                case int n: output.Write(n); break;
                case uint n: output.Write(n); break;
                case long n: output.Write(n); break;
                case ulong n: output.Write(n); break;
                case float n: output.Write(n); break;
                case double n: output.Write(n); break;
                default: throw new NotSupportedException(type.ToString());
            }
            return value;
        }
        value ??= Activator.CreateInstance(type);
        Fields(type, value);
        return value;
    }

    private object Reference(Type declared, object value)
    {
        if (!Reading)
        {
            if (value == null || _ids.ContainsKey(value))
            {
                output.Write(value == null ? 0 : _ids[value]);
                return value;
            }
            _ids.Add(value, _ids.Count + 1);
            Number(-1);
        }
        else
        {
            int id = Number(0);
            if (id == 0) return null;
            if (id != -1)
            {
                if ((uint)id >= _objects.Count || !declared.IsInstanceOfType(_objects[id]))
                    throw new InvalidDataException("Invalid snapshot reference.");
                return _objects[id];
            }
        }

        Type type = ConcreteType(declared, value);
        if (type == typeof(FastNoiseLite))
        {
            var noise = (FastNoiseLite)value;
            if (Reading) value = TerrainLandforms.MakeNoise(input.ReadInt32(), input.ReadSingle(), input.ReadInt32());
            else
            {
                output.Write(noise.Seed);
                output.Write(noise.Frequency);
                output.Write(noise.FractalOctaves);
            }
        }
        else if (type == typeof(HumanRouteGrid))
        {
            // Cached neighbors and search stamps are disposable, unlike active routes.
            if (Reading) value = new HumanRouteGrid(new TerrainGrid(new(size, size)));
        }
        else
        {
            if (type.IsArray)
            {
                int length = Length((value as Array)?.Length ?? 0);
                if (Reading) value = Array.CreateInstance(type.GetElementType(), length);
            }
            else if (Reading) value = Shell(type);
            _pending.Enqueue((type, value));
        }
        if (Reading) _objects.Add(value);
        return value;
    }

    private Type ConcreteType(Type declared, object value)
    {
        if (declared == typeof(Random))
        {
            if (!Reading && value is not SimulationRandom)
                throw new NotSupportedException("Persistent random streams must use SimulationRandom.");
            return typeof(SimulationRandom);
        }
        if (declared.IsSealed) return declared;
        if (declared.IsGenericType && declared.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            // Collection expressions may produce private compiler wrappers.
            var list = typeof(List<>).MakeGenericType(declared.GenericTypeArguments);
            if (Number(value is Array ? 1 : 0) == 1) return declared.GenericTypeArguments[0].MakeArrayType();
            return list;
        }
        if (declared.Assembly != typeof(SnapshotCodec).Assembly) return declared;
        if (!_variants.TryGetValue(declared, out var choices))
            _variants[declared] = choices = declared.Assembly.GetTypes()
                .Where(t => !t.IsAbstract && declared.IsAssignableFrom(t))
                .OrderBy(t => t.FullName, StringComparer.Ordinal).ToArray();
        int index = Number(Reading ? 0 : Array.IndexOf(choices, value.GetType()));
        if ((uint)index >= choices.Length) throw new InvalidDataException(declared.ToString());
        return choices[index];
    }

    private static bool IsHeap(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(PriorityQueue<,>);

    private static object Shell(Type type)
    {
        if (type == typeof(WorldHumans)) return new WorldHumans();
        if (type == typeof(WorldAnimals)) return new WorldAnimals();
        if (type == typeof(SimulationRandom)) return new SimulationRandom(0);
        if (typeof(IEnumerable).IsAssignableFrom(type) || IsHeap(type))
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(SortedDictionary<,>))
                return Activator.CreateInstance(type, StringComparer.Ordinal);
            return Activator.CreateInstance(type);
        }
        if (type.Assembly != typeof(SnapshotCodec).Assembly || typeof(GodotObject).IsAssignableFrom(type))
            throw new NotSupportedException(type.ToString());
        return RuntimeHelpers.GetUninitializedObject(type);
    }

    private void Fields(Type type, object value)
    {
        if (!_fields.TryGetValue(type, out var fields))
        {
            var all = new List<FieldInfo>();
            for (var current = type; current != typeof(object) && current != typeof(RefCounted)
                    && current != typeof(Random) && current != typeof(ValueType); current = current.BaseType)
                all.AddRange(current.GetFields(BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(f => !f.IsDefined(typeof(NonSerializedAttribute)) && !typeof(Delegate).IsAssignableFrom(f.FieldType))
                    .OrderBy(f => f.Name, StringComparer.Ordinal));
            if (type == typeof(HumanAgent))
            {
                all.RemoveAll(f => f.GetCustomAttribute<HistoricalAttribute>()?.Since > version);
                _historicalFields = all.Where(f => f.IsDefined(typeof(HistoricalAttribute))).ToArray();
            }
            _fields[type] = fields = all.ToArray();
        }
        // The marker precedes the fields: on read, Death is not populated yet.
        if (version >= 20 && value is HumanAgent human)
        {
            bool archived = Reading ? input.ReadBoolean() : human.Death != HumanDeath.None;
            if (!Reading) output.Write(archived);
            if (archived) fields = _historicalFields;
        }
        foreach (var field in fields)
        {
            if (Reading) field.SetValue(value, Value(field.FieldType, null));
            else Value(field.FieldType, field.GetValue(value));
        }
    }

    private void Elements(Array array)
    {
        var element = array.GetType().GetElementType();
        if (element.IsPrimitive)
        {
            int length = Buffer.ByteLength(array);
            var bytes = new byte[length];
            if (Reading)
            {
                input.BaseStream.ReadExactly(bytes);
                Buffer.BlockCopy(bytes, 0, array, 0, length);
            }
            else
            {
                Buffer.BlockCopy(array, 0, bytes, 0, length);
                output.Write(bytes);
            }
            return;
        }
        for (int i = 0; i < array.Length; i++)
            if (Reading) array.SetValue(Value(element, null), i);
            else Value(element, array.GetValue(i));
    }

    private void Collection(Type type, object value)
    {
        if (!_collections.TryGetValue(type, out var transfer))
        {
            var method = IsHeap(type) ? nameof(Heap)
                : type.GenericTypeArguments.Length == 2 ? nameof(Map) : nameof(Sequence);
            transfer = typeof(SnapshotCodec).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .MakeGenericMethod(type.GenericTypeArguments).CreateDelegate<Action<object>>(this);
            _collections.Add(type, transfer);
        }
        transfer(value);
    }

    private T Read<T>() => (T)Value(typeof(T), null);

    private void Sequence<T>(object value)
    {
        var items = (IReadOnlyCollection<T>)value;
        int count = Length(items.Count);
        if (!Reading)
            foreach (var item in items) Value(typeof(T), item);
        else if (value is Queue<T> queue)
            for (int i = 0; i < count; i++) queue.Enqueue(Read<T>());
        else
            for (int i = 0; i < count; i++) ((ICollection<T>)value).Add(Read<T>());
    }

    private void Map<TKey, TValue>(object value)
    {
        var map = (IDictionary<TKey, TValue>)value;
        int count = Length(map.Count);
        if (Reading)
            for (int i = 0; i < count; i++) map.Add(Read<TKey>(), Read<TValue>());
        else
            foreach (var (key, item) in map)
            {
                Value(typeof(TKey), key);
                Value(typeof(TValue), item);
            }
    }

    private void Heap<T, TPriority>(object value)
    {
        var heap = (PriorityQueue<T, TPriority>)value;
        int count = Length(heap.Count);
        if (Reading)
            for (int i = 0; i < count; i++) heap.Enqueue(Read<T>(), Read<TPriority>());
        else
            foreach (var (item, priority) in heap.UnorderedItems)
            {
                Value(typeof(T), item);
                Value(typeof(TPriority), priority);
            }
    }
}
