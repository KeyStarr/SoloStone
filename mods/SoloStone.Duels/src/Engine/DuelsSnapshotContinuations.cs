using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// 0.30: lets the engine's game snapshot (Game.SaveSnapshot, taken by RewindRules.TryBegin when a Rewind card is played)
    /// carry the runtime callbacks of Duels treasures, so Rewind works in Duels runs.
    ///
    /// ROOT CAUSE of "Rewind does not work for the player". A snapshot accepts only callbacks that belong to card definitions
    /// (ContinuationRegistry). Many Duels treasures build their auras and triggers when the match starts (or when an active
    /// treasure is played): a CustomTask / SelfCondition / trigger whose delegate is a Duels lambda created for THIS match.
    /// Game.SaveSnapshot threw "Unsupported snapshot continuation" for them, DuelsRewindGuard (0.25) turned that into "no
    /// Rewind this time", and every Rewind card in such a run (41 of 143 passive treasures, 0.30 probe) silently resolved
    /// without its Rewind choice - for the player and the AI alike.
    ///
    /// HOW. A restore re-creates every entity, so whitelisting a closure is not enough: a lambda that captured the match's
    /// Controller or the treasure's source entity must be rebuilt against the RESTORED objects. Therefore:
    ///  - Save: ContinuationRegistry.Key(callback) answers a key "duels-closure/v1/n" for a Duels callback the engine does not
    ///    know (definition callbacks keep their engine key). The codec then writes callback.Target; a Write prefix replaces that
    ///    one target by a capsule the codec can store: object[] { header, display type, captured field values }. Engine
    ///    objects (entities, controllers, cards, collections) inside it are ordinary graph references; nested closure scopes
    ///    become nested capsules; other Duels objects (the content registry, content entries) and other unsupported objects
    ///    are stored by reference (they are definitions, not match state). Identity is kept per save (two lambdas of one scope
    ///    share one capsule).
    ///  - Load: ContinuationRegistry.Resolve(key, owner) rebuilds the display object from the capsule (restored references)
    ///    and creates the delegate on it. Identity is kept per decoded capsule.
    /// Nothing changes for callbacks of other assemblies or for card-definition callbacks. Keys live only in this process,
    /// like the Rewind baseline bytes themselves (SoloStone never writes a snapshot to disk).
    /// </summary>
    public static class DuelsSnapshotContinuations
    {
        public static bool Installed;
        public static string InstallError;
        public static int Encoded, Decoded, Rebuilt;
        public static Action<string> Log;

        private const string ClosureHeader = "duels-closure-v1", RefHeader = "duels-ref-v1", KeyPrefix = "duels-closure/v1/";
        private static readonly Assembly Mine = typeof(DuelsSnapshotContinuations).Assembly;
        private static Assembly engine;
        private static MethodInfo isDefinition;

        private sealed class Callback { public Type DelegateType; public MethodInfo Method; }
        private static readonly object gate = new object();
        private static readonly Dictionary<string, Callback> byKey = new Dictionary<string, Callback>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> keyOf = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, object> refs = new Dictionary<string, object>(StringComparer.Ordinal);
        private static readonly Dictionary<object, string> refIds = new Dictionary<object, string>(RefEq.Instance);
        private static readonly ConditionalWeakTable<object[], object> decodedCapsules = new ConditionalWeakTable<object[], object>();

        [ThreadStatic] private static object pendingTarget;
        [ThreadStatic] private static Dictionary<object, object[]> saveCapsules;
        [ThreadStatic] private static int saveDepth;

        public static bool Install(Harmony harmony)
        {
            if (Installed) return true;
            try
            {
                engine = typeof(Game).Assembly;
                var registry = engine.GetType("SabberStoneCore.Model.Snapshots.ContinuationRegistry", true);
                var codec = engine.GetType("SabberStoneCore.Model.Snapshots.SnapshotCodec", true);
                var key = AccessTools.Method(registry, "Key", new[] { typeof(Delegate) });
                var resolve = AccessTools.Method(registry, "Resolve", new[] { typeof(string), typeof(object) });
                isDefinition = AccessTools.Method(registry, "IsDefinition", new[] { typeof(Delegate) });
                var write = AccessTools.Method(codec, "Write", new[] { typeof(object), typeof(int) });
                var save = AccessTools.Method(codec, "Save", new[] { typeof(Game), typeof(bool) });
                if (key == null || resolve == null || isDefinition == null || write == null || save == null)
                    throw new MissingMethodException("ContinuationRegistry.Key/Resolve/IsDefinition or SnapshotCodec.Write/Save");
                harmony.Patch(key, prefix: new HarmonyMethod(typeof(DuelsSnapshotContinuations), "BeforeKey"));
                harmony.Patch(resolve, prefix: new HarmonyMethod(typeof(DuelsSnapshotContinuations), "BeforeResolve"));
                harmony.Patch(write, prefix: new HarmonyMethod(typeof(DuelsSnapshotContinuations), "BeforeWrite"));
                harmony.Patch(save, prefix: new HarmonyMethod(typeof(DuelsSnapshotContinuations), "BeforeSave"),
                    finalizer: new HarmonyMethod(typeof(DuelsSnapshotContinuations), "AfterSave"));
                Installed = true;
            }
            catch (Exception e) { InstallError = e.GetBaseException().Message; }
            return Installed;
        }

        /// <summary>True for a callback this bridge carries (a Duels method the engine has no definition key for).</summary>
        public static bool Carries(Delegate callback, object registry)
        {
            if (callback == null || callback.Method == null || callback.Method.DeclaringType == null || callback.Method.DeclaringType.Assembly != Mine) return false;
            try { return !(bool)isDefinition.Invoke(registry, new object[] { callback }); } catch (Exception) { return false; }
        }

        // ---- save ------------------------------------------------------------------------------------------------------------

        private static void BeforeSave()
        {
            if (saveDepth++ == 0) saveCapsules = new Dictionary<object, object[]>(RefEq.Instance);
        }

        private static Exception AfterSave(Exception __exception)
        {
            if (--saveDepth <= 0) { saveDepth = 0; saveCapsules = null; pendingTarget = null; }
            return __exception;
        }

        private static bool BeforeKey(object __instance, Delegate callback, ref string __result)
        {
            if (!Carries(callback, __instance)) return true;
            var method = callback.Method;
            string id = callback.GetType().AssemblyQualifiedName + "|" + method.Module.ModuleVersionId.ToString("N") + "|" + method.MetadataToken;
            lock (gate)
            {
                string key;
                if (!keyOf.TryGetValue(id, out key))
                {
                    key = KeyPrefix + keyOf.Count + "/" + method.DeclaringType.Name + "." + method.Name;
                    keyOf[id] = key;
                    byKey[key] = new Callback { DelegateType = callback.GetType(), Method = method };
                }
                __result = key;
            }
            // the codec writes callback.Target right after this key (non-definition key): BeforeWrite swaps it for a capsule
            pendingTarget = callback.Target;
            return false;
        }

        private static void BeforeWrite(ref object value)
        {
            if (value == null || pendingTarget == null || !ReferenceEquals(value, pendingTarget)) return;
            pendingTarget = null;
            value = Encode(value);
        }

        private static object Encode(object value)
        {
            if (value == null) return null;
            var type = value.GetType();
            if (!IsDisplay(type))
                return type.Assembly == engine ? value : (object)Ref(value);
            object[] known;
            var cache = saveCapsules ?? (saveCapsules = new Dictionary<object, object[]>(RefEq.Instance));
            if (cache.TryGetValue(value, out known)) return known;
            var fields = Fields(type);
            var capsule = new object[2 + fields.Length];
            capsule[0] = ClosureHeader;
            capsule[1] = type.FullName;
            cache[value] = capsule;   // before the fields: a cycle refers to this capsule
            for (int i = 0; i < fields.Length; i++) capsule[2 + i] = Field(fields[i].GetValue(value));
            Encoded++;
            return capsule;
        }

        /// <summary>A captured value as the codec can store it.</summary>
        private static object Field(object v)
        {
            if (v == null || v is string || v is Delegate) return v;
            var t = v.GetType();
            if (t.IsPrimitive || t.IsEnum || t == typeof(DateTime) || t == typeof(TimeSpan)) return v;
            if (t.Assembly == Mine) return IsDisplay(t) ? (object)Encode(v) : Ref(v);
            if (t.Assembly == engine) return v;
            if (t.IsArray && Storable(t.GetElementType())) return v;
            if (t.IsGenericType && t.Assembly == typeof(object).Assembly && t.GetGenericArguments().All(Storable))
            {
                var g = t.GetGenericTypeDefinition();
                if (g == typeof(List<>) || g == typeof(Dictionary<,>) || g == typeof(HashSet<>) || g == typeof(Queue<>) || g == typeof(Stack<>)
                    || g == typeof(KeyValuePair<,>) || g == typeof(Nullable<>)) return v;
            }
            return Ref(v);   // anything else is kept by reference (definitions / services, not match state)
        }

        private static bool Storable(Type t)
        {
            if (t == typeof(object) || t == typeof(string) || t.IsPrimitive || t.IsEnum) return true;
            if (t.Assembly == engine) return true;
            if (typeof(Delegate).IsAssignableFrom(t)) return true;
            return false;
        }

        private static object[] Ref(object v)
        {
            lock (gate)
            {
                string id;
                if (!refIds.TryGetValue(v, out id))
                {
                    id = refIds.Count.ToString();
                    refIds[v] = id;
                    refs[id] = v;
                }
                return new object[] { RefHeader, id };
            }
        }

        // ---- load ------------------------------------------------------------------------------------------------------------

        private static bool BeforeResolve(string key, object owner, ref Delegate __result)
        {
            if (key == null || !key.StartsWith(KeyPrefix, StringComparison.Ordinal)) return true;
            Callback cb;
            lock (gate) if (!byKey.TryGetValue(key, out cb)) throw new SerializationException("Unknown Duels snapshot continuation (not saved by this process): " + key);
            object target = Decode(owner);
            __result = cb.Method.IsStatic && target == null
                ? Delegate.CreateDelegate(cb.DelegateType, cb.Method)
                : Delegate.CreateDelegate(cb.DelegateType, target, cb.Method);
            Rebuilt++;
            return false;
        }

        private static object Decode(object value)
        {
            var capsule = value as object[];
            if (capsule == null || capsule.Length < 2 || !(capsule[0] is string)) return value;
            string header = (string)capsule[0];
            if (header == RefHeader)
            {
                lock (gate)
                {
                    object found;
                    if (!refs.TryGetValue((string)capsule[1], out found)) throw new SerializationException("Unknown Duels snapshot reference " + capsule[1]);
                    return found;
                }
            }
            if (header != ClosureHeader) return value;
            object done;
            if (decodedCapsules.TryGetValue(capsule, out done)) return done;
            var type = Mine.GetType((string)capsule[1], true);
            var instance = FormatterServices.GetUninitializedObject(type);
            decodedCapsules.Add(capsule, instance);
            var fields = Fields(type);
            if (capsule.Length != 2 + fields.Length) throw new SerializationException("Duels closure capsule of " + type.Name + " has " + (capsule.Length - 2) + " fields, the type " + fields.Length);
            for (int i = 0; i < fields.Length; i++)
            {
                object v = Decode(capsule[2 + i]);
                var ft = fields[i].FieldType;
                if (v != null && ft.IsPrimitive && v.GetType() != ft) v = Convert.ChangeType(v, ft, System.Globalization.CultureInfo.InvariantCulture);
                fields[i].SetValue(instance, v);
            }
            Decoded++;
            return instance;
        }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        private static readonly Dictionary<Type, FieldInfo[]> fieldCache = new Dictionary<Type, FieldInfo[]>();
        private static FieldInfo[] Fields(Type type)
        {
            lock (fieldCache)
            {
                FieldInfo[] f;
                if (!fieldCache.TryGetValue(type, out f))
                {
                    f = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
                    fieldCache[type] = f;
                }
                return f;
            }
        }

        /// <summary>A compiler-generated closure scope (C# 5 "&lt;&gt;c__DisplayClass..") of this assembly.</summary>
        private static bool IsDisplay(Type t)
        {
            return t.Assembly == Mine && !t.IsValueType && t.Name.IndexOf("DisplayClass", StringComparison.Ordinal) >= 0
                && t.IsDefined(typeof(CompilerGeneratedAttribute), false);
        }

        private sealed class RefEq : IEqualityComparer<object>
        {
            internal static readonly RefEq Instance = new RefEq();
            public new bool Equals(object x, object y) { return ReferenceEquals(x, y); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }
    }
}
