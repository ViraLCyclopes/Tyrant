using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Tyrant.Framework.Core;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// Rig edits in game, in the game's own animal pipeline (PrehistoricKingdom.IK.PKSolverScheduler):
    /// <list type="number">
    /// <item>Before the game copies the bones into its job tree (prefix on OnBeginLateUpdate, or OnBeforeLateUpdate on games
    /// before December 2026; <see cref="RigHooks.BeforeCopy"/>): each edited bone the animator wrote this frame gets its offset
    /// composed on the animated value.</item>
    /// <item>After the growth job, before IK phase B and the write-back (postfix on OnAfterLateUpdate): where the growth job
    /// put a bone's position or scale back in the game's virtual bone tree, the offset is composed on the growth value there,
    /// so the game's IK and the rendered mesh both see it (rig spike round 5).</item>
    /// <item>After the write-back (postfix on OnAfterPostLateUpdate): each bone's final value is noted, so step 1 can tell a
    /// frame the animator wrote from one it skipped (offscreen animals keep last frame's values).</item>
    /// </list>
    /// </summary>
    internal static class RigModule
    {
        private const float Same = 1e-6f;

        private sealed class Bone
        {
            public Transform Transform = null!;
            public RigOffset Offset;
            public bool Translation;
            public int TransformId;
            public readonly RigBoneState State = new RigBoneState();
            public Vector3 CopiedPosition, CopiedScale;
            public object? Virtual; // the game's VLib.VirtualValueTransform for this bone (a handle on native memory)
            public readonly MissingBone Missing = new MissingBone();
        }

        private sealed class Animal
        {
            public Component Owner = null!;
            public ModelSet From = null!; // whose edit it is
            public long Ticks; // spent on it since RestartCosts, while the performance report is on
            public bool Complete = true; // false: a bone of the edit was not found, so it is looked for again
            public readonly object?[] Lookup = new object?[2];
            public readonly List<Bone> Bones = new List<Bone>();
            public int RootId;
        }

        private static readonly Dictionary<int, Animal> Animals = new Dictionary<int, Animal>();
        private static readonly List<int> Gone = new List<int>();
        private static readonly HashSet<string> Missing = new HashSet<string>(StringComparer.Ordinal);
        private static readonly long[] StepTicks = new long[3];
        private static int _timedFrames;
        private static bool _patched;
        private static int _failures;

        // The game's virtual bone tree, by reflection (the repo has no game assemblies).
        private static PropertyInfo? _native, _valueCopy, _transformTree, _localPosition, _localScale, _isCreated, _transformId, _treeIsCreated;
        private static FieldInfo? _skeleton, _x, _y, _z;
        private static MethodInfo? _tryGet, _tryGetBone;
        private static Type? _float3;
        private static object? _rootBone;

        // The same members as compiled calls (CompiledAccess): they run for every edited bone of every animal, every frame.
        private static ReadVector? _readPosition, _readScale;
        private static Action<object, float, float, float>? _writePosition, _writeScale;
        private static Func<object, bool>? _created, _treeExists;
        private static Func<object, int>? _id;
        private static bool _compiled, _readChecked, _writeChecked;

        /// <summary>True once rig edits are hooked into the game (false: they are off, e.g. after a game update).</summary>
        public static bool Active { get; private set; }

        public static void Start(HarmonyLib.Harmony harmony)
        {
            if (_patched) return;
            var scheduler = AccessTools.TypeByName("PrehistoricKingdom.IK.PKSolverScheduler");
            var hook = scheduler == null ? null : RigHooks.BeforeCopy(AccessTools.GetDeclaredMethods(scheduler).Select(m => m.Name));
            var before = hook == null ? null : AccessTools.Method(scheduler, hook);
            if (before == null)
            {
                FrameworkMod.Log.Warning("Rig edits are off: the game's PKSolverScheduler.OnBeginLateUpdate / OnBeforeLateUpdate was not found (game updated?).");
                return;
            }
            harmony.Patch(before, prefix: new HarmonyMethod(typeof(RigModule), nameof(AfterAnimation)));
            Active = true;
            var final = AccessTools.Method(scheduler, "OnAfterPostLateUpdate");
            if (final != null) harmony.Patch(final, postfix: new HarmonyMethod(typeof(RigModule), nameof(AfterWriteBack)));
            var growth = AccessTools.Method(scheduler, "OnAfterLateUpdate");
            if (growth != null && Reflect()) harmony.Patch(growth, postfix: new HarmonyMethod(typeof(RigModule), nameof(AfterGrowth)));
            else FrameworkMod.Log.Warning("Rig edits on bones the game's growth sets are off: the game's bone tree was not found (game updated?).");
            _patched = true;
        }

        private static bool Reflect()
        {
            var animal = AccessTools.TypeByName("PrehistoricKingdom.Animal");
            _native = animal == null ? null : AccessTools.Property(animal, "Native");
            _valueCopy = _native == null ? null : AccessTools.Property(_native.PropertyType, "ValueCopy");
            _skeleton = _valueCopy == null ? null : AccessTools.Field(_valueCopy.PropertyType, "skeleton");
            _transformTree = _skeleton == null ? null : AccessTools.Property(_skeleton.FieldType, "TransformTree");
            var virtualType = AccessTools.TypeByName("VLib.VirtualValueTransform");
            _tryGet = _transformTree == null || virtualType == null ? null
                : AccessTools.Method(_transformTree.PropertyType, "TryGetTransformUNSAFE", new[] { typeof(Transform), virtualType.MakeByRefType() });
            var boneEnum = AccessTools.TypeByName("AnimalsV2.Internal.Systems.Animation.Enum.AnimalBone");
            _tryGetBone = _skeleton == null || boneEnum == null || virtualType == null ? null
                : AccessTools.Method(_skeleton.FieldType, "TryGetBoneTransform", new[] { boneEnum, virtualType.MakeByRefType() });
            try
            {
                _rootBone = boneEnum == null ? null : Enum.Parse(boneEnum, "Root");
            }
            catch (ArgumentException)
            {
                _rootBone = null;
            }
            if (virtualType != null)
            {
                _localPosition = AccessTools.Property(virtualType, "localPosition");
                _localScale = AccessTools.Property(virtualType, "localScale");
                _isCreated = AccessTools.Property(virtualType, "IsCreated");
                _transformId = AccessTools.Property(virtualType, "TransformID");
            }
            _float3 = _localPosition?.PropertyType;
            _x = _float3 == null ? null : AccessTools.Field(_float3, "x");
            _y = _float3 == null ? null : AccessTools.Field(_float3, "y");
            _z = _float3 == null ? null : AccessTools.Field(_float3, "z");
            _treeIsCreated = _transformTree == null ? null : AccessTools.Property(_transformTree.PropertyType, "IsCreated");
            var found = _tryGet != null && _localPosition != null && _localScale != null && _isCreated != null && _transformId != null
                && _float3 != null && _x != null && _y != null && _z != null && _localScale.PropertyType == _float3;
            if (found) Compile();
            return found;
        }

        /// <summary>Compiled calls for the bone tree's members; when they cannot be made, plain reflection does the same work, slower.</summary>
        private static void Compile()
        {
            try
            {
                _readPosition = CompiledAccess.VectorReader(_localPosition!, _x!, _y!, _z!);
                _readScale = CompiledAccess.VectorReader(_localScale!, _x!, _y!, _z!);
                _writePosition = CompiledAccess.VectorWriter(_localPosition!);
                _writeScale = CompiledAccess.VectorWriter(_localScale!);
                _created = CompiledAccess.Getter<bool>(_isCreated!);
                _id = CompiledAccess.Getter<int>(_transformId!);
                _treeExists = _treeIsCreated == null ? null : CompiledAccess.Getter<bool>(_treeIsCreated);
                _compiled = true;
            }
            catch (Exception ex)
            {
                UseReflection("they could not be compiled (" + ex.GetBaseException().Message + ")");
            }
        }

        private static void UseReflection(string why)
        {
            _compiled = false;
            _readPosition = (object v, out float x, out float y, out float z) => ReadSlow(_localPosition!, v, out x, out y, out z);
            _readScale = (object v, out float x, out float y, out float z) => ReadSlow(_localScale!, v, out x, out y, out z);
            _writePosition = (v, x, y, z) => _localPosition!.SetValue(v, Make(x, y, z), null);
            _writeScale = (v, x, y, z) => _localScale!.SetValue(v, Make(x, y, z), null);
            _created = v => (bool)_isCreated!.GetValue(v, null);
            _id = v => (int)_transformId!.GetValue(v, null);
            _treeExists = _treeIsCreated == null ? (Func<object, bool>?)null : v => (bool)_treeIsCreated.GetValue(v, null);
            FrameworkMod.Log.Msg("Rig edits use the slower way to reach the game's bone tree: " + why + ".");
        }

        private static void ReadSlow(PropertyInfo property, object v, out float x, out float y, out float z)
        {
            var value = Read(property.GetValue(v, null));
            (x, y, z) = (value.x, value.y, value.z);
        }

        /// <summary>The model set whose rig edit the animal wears (null: none); called whenever its model is chosen (spawn, skin change).</summary>
        public static void Set(object animal, ModelSet? from)
        {
            var rig = from?.Rig;
            if (Animals.Count == 0 && (rig == null || rig.Count == 0)) return;
            if (!(animal is Component owner) || owner == null) return;
            var id = owner.GetInstanceID();
            if (Animals.TryGetValue(id, out var previous))
            {
                // The same visual setup can run repeatedly. Preserve the last pose so a move is not
                // applied twice to a bone the animator did not reset. Rebind if the skeleton was replaced.
                if (ReferenceEquals(previous.Owner, owner) && ReferenceEquals(previous.From.Rig, rig)
                    && previous.Complete && StillBound(previous)) return;
                Animals.Remove(id);
            }
            if (from == null || rig == null || rig.Count == 0) return;
            var byName = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var t in owner.GetComponentsInChildren<Transform>(true))
            {
                var name = t.name;
                if (!byName.ContainsKey(name)) byName[name] = t;
            }
            var entry = new Animal { Owner = owner, From = from };
            foreach (var pair in rig)
            {
                var translation = RigBoneState.IsTranslation(pair.Value);
                if (translation && pair.Value.Move == RigVector3.Zero) continue;
                if (byName.TryGetValue(pair.Key, out var t))
                {
                    entry.Bones.Add(new Bone { Transform = t, TransformId = t.GetInstanceID(), Offset = pair.Value, Translation = translation });
                    continue;
                }
                entry.Complete = false;
                if (Missing.Add(pair.Key)) FrameworkMod.Log.Warning($"Rig edit bone '{pair.Key}' is not on {owner.name}; it is skipped (game updated?).");
            }
            if (entry.Bones.Count > 0) Animals[id] = entry;
        }

        private static bool StillBound(Animal animal)
        {
            var root = animal.Owner.transform;
            foreach (var bone in animal.Bones)
                if (bone.Transform == null || !bone.Transform.IsChildOf(root)) return false;
            return true;
        }

        // ---- step 1: on the animator's values ----

        public static void AfterAnimation()
        {
            PerformanceModule.Enter(CostPart.Rigs);
            try
            {
                _timedFrames++;
                ForEachAnimal(0, ComposeAnimated);
            }
            catch (Exception ex)
            {
                Fail("Rig edits failed this frame: ", ex);
            }
            finally { PerformanceModule.Leave(); }
        }

        private static void ComposeAnimated(Animal animal)
        {
            foreach (var bone in animal.Bones)
            {
                var t = bone.Transform;
                if (t == null) continue;
                if (bone.Translation)
                {
                    var local = t.localPosition;
                    var moved = new RigVector3(local.x, local.y, local.z);
                    if (bone.State.ComposeTranslation(bone.Offset.Move, ref moved))
                        t.localPosition = local = new Vector3(moved.X, moved.Y, moved.Z);
                    bone.CopiedPosition = local;
                    continue;
                }
                t.GetLocalPositionAndRotation(out var p, out var r);
                var s = t.localScale;
                var position = new RigVector3(p.x, p.y, p.z);
                var rotation = new RigQuaternion(r.x, r.y, r.z, r.w);
                var scale = new RigVector3(s.x, s.y, s.z);
                // The offset goes on once per value the animator wrote; a channel it left alone keeps its edit (RigBoneState).
                if (bone.State.Compose(bone.Offset, ref position, ref rotation, ref scale))
                {
                    p = new Vector3(position.X, position.Y, position.Z);
                    s = new Vector3(scale.X, scale.Y, scale.Z);
                    t.SetLocalPositionAndRotation(p, new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W));
                    t.localScale = s;
                }
                bone.CopiedPosition = p; // what the game copies into its tree now
                bone.CopiedScale = s;
            }
        }

        // ---- step 2: on the growth job's values, in the game's tree ----

        public static void AfterGrowth()
        {
            PerformanceModule.Enter(CostPart.Rigs);
            try
            {
                ForEachAnimal(1, ComposeGrowth);
            }
            catch (Exception ex)
            {
                Fail("Rig edits on growth bones failed this frame: ", ex);
            }
            finally { PerformanceModule.Leave(); }
        }

        private static void ComposeGrowth(Animal animal)
        {
            // Lazily read the current native tree once for all unbound bones in this pass.
            object? skeleton = null, tree = null;
            foreach (var bone in animal.Bones)
            {
                var v = VirtualOf(animal, bone, ref skeleton, ref tree);
                if (v == null) continue;
                _readPosition!(v, out var px, out var py, out var pz);
                // Validate both compiled getters once. Subsequent translation edits only need position.
                float sx = 0, sy = 0, sz = 0;
                if (!bone.Translation || (_compiled && !_readChecked)) _readScale!(v, out sx, out sy, out sz);
                if (_compiled && !_readChecked)
                {
                    // Once: the compiled reads must give what reflection gives, or reflection is used from here on.
                    _readChecked = true;
                    ReadSlow(_localPosition!, v, out var cx, out var cy, out var cz);
                    ReadSlow(_localScale!, v, out var dx, out var dy, out var dz);
                    if (!(px == cx && py == cy && pz == cz && sx == dx && sy == dy && sz == dz))
                    {
                        UseReflection("a compiled read differed");
                        (px, py, pz, sx, sy, sz) = (cx, cy, cz, dx, dy, dz);
                    }
                }
                var p = new Vector3(px, py, pz);

                var o = bone.Offset;
                // Only where the growth job wrote over what step 1 left (never the grounder's root, never a bone it left alone).
                if (!Near(p, bone.CopiedPosition, Same))
                {
                    var g = new RigVector3(p.x, p.y, p.z);
                    var composed = o.Move + (bone.Translation ? g : o.Rotate.Rotate(o.Scale * g));
                    Write(_writePosition!, _localPosition!, v, composed);
                }
                if (!bone.Translation && !Near(new Vector3(sx, sy, sz), bone.CopiedScale, 1e-4f))
                {
                    var composed = o.Scale * new RigVector3(sx, sy, sz);
                    Write(_writeScale!, _localScale!, v, composed);
                }
            }
        }

        private static void Write(Action<object, float, float, float> write, PropertyInfo property, object v, RigVector3 value)
        {
            write(v, value.X, value.Y, value.Z);
            if (!_compiled || _writeChecked) return;
            // Once: the compiled write must be what reflection reads back (a scale is rounded), or reflection is used from here on.
            _writeChecked = true;
            ReadSlow(property, v, out var x, out var y, out var z);
            if (CompiledAccess.Landed(value, new RigVector3(x, y, z))) return;
            UseReflection("a compiled write did not land");
            property.SetValue(v, Make(value.X, value.Y, value.Z), null);
        }

        /// <summary>The bone's handle in the game's tree; checked every time (a respawned skeleton gets a new tree).</summary>
        private static object? VirtualOf(Animal animal, Bone bone, ref object? skeleton, ref object? tree)
        {
            var t = bone.Transform;
            if (t == null) return null;
            if (bone.Virtual != null && _created!(bone.Virtual) && _id!(bone.Virtual) == bone.TransformId)
                return bone.RootIdIsThis(animal) ? null : bone.Virtual;
            bone.Virtual = null;
            if (bone.Missing.StillMissing(_treeExists)) return null;
            if (tree == null)
            {
                var native = _native!.GetValue(animal.Owner, null);
                skeleton = _skeleton!.GetValue(_valueCopy!.GetValue(native, null));
                tree = _transformTree!.GetValue(skeleton, null);
            }
            var args = animal.Lookup;
            try
            {
                args[0] = t;
                if (!(bool)_tryGet!.Invoke(tree, args) || args[1] == null)
                {
                    bone.Missing.NotIn(tree!);
                    return null;
                }
                var handle = args[1];
                if (animal.RootId == 0 && _tryGetBone != null && _rootBone != null)
                {
                    args[0] = _rootBone;
                    args[1] = null;
                    if ((bool)_tryGetBone.Invoke(skeleton, args) && args[1] != null)
                        animal.RootId = (int)_transformId!.GetValue(args[1], null);
                }
                bone.Virtual = handle;
            }
            finally { args[0] = args[1] = null; }
            return bone.RootIdIsThis(animal) ? null : bone.Virtual;
        }

        private static bool RootIdIsThis(this Bone bone, Animal animal) => animal.RootId != 0 && bone.TransformId == animal.RootId;

        // ---- after the write-back: what each bone ends the frame as ----

        public static void AfterWriteBack()
        {
            PerformanceModule.Enter(CostPart.Rigs);
            try
            {
                ForEachAnimal(2, animal =>
                {
                    foreach (var bone in animal.Bones)
                    {
                        var t = bone.Transform;
                        if (t == null) continue;
                        if (bone.Translation)
                        {
                            var local = t.localPosition;
                            bone.State.NoteFinalPosition(new RigVector3(local.x, local.y, local.z));
                            continue;
                        }
                        t.GetLocalPositionAndRotation(out var p, out var r);
                        var s = t.localScale;
                        bone.State.NoteFinal(new RigVector3(p.x, p.y, p.z), new RigQuaternion(r.x, r.y, r.z, r.w), new RigVector3(s.x, s.y, s.z));
                    }
                });
            }
            catch (Exception ex)
            {
                Fail("Rig edits failed this frame: ", ex);
            }
            finally { PerformanceModule.Leave(); }
        }

        private static void ForEachAnimal(int step, Action<Animal> each)
        {
            if (Animals.Count == 0) return;
            Gone.Clear();
            var timed = PerformanceModule.IsOn;
            var last = timed ? Stopwatch.GetTimestamp() : 0;
            foreach (var pair in Animals)
            {
                if (pair.Value.Owner == null) Gone.Add(pair.Key);
                else each(pair.Value);
                if (!timed) continue;
                var now = Stopwatch.GetTimestamp();
                pair.Value.Ticks += now - last;
                StepTicks[step] += now - last;
                last = now;
            }
            foreach (var id in Gone) Animals.Remove(id);
        }

        // ---- for the performance report ----

        /// <summary>Whose rig edits took how long per frame since <see cref="RestartCosts"/>; null when no animal has one.</summary>
        public static RigCosts? Costs()
        {
            if (Animals.Count == 0 || _timedFrames == 0) return null;
            var ms = 1000.0 / Stopwatch.Frequency / _timedFrames;
            var costs = new RigCosts { AnimationMs = StepTicks[0] * ms, GrowthMs = StepTicks[1] * ms, FinalMs = StepTicks[2] * ms };
            foreach (var animal in Animals.Values)
            {
                if (animal.Owner == null) continue;
                var (moved, unlisted) = (0, 0);
                foreach (var bone in animal.Bones)
                {
                    if (bone.Translation) moved++;
                    if (bone.Missing.StillMissing(_treeExists)) unlisted++;
                }
                costs.Add(animal.From.ModId, animal.From.Target, animal.Bones.Count, moved, unlisted, animal.Ticks * ms);
            }
            return costs;
        }

        public static void RestartCosts()
        {
            _timedFrames = 0;
            Array.Clear(StepTicks, 0, StepTicks.Length);
            foreach (var animal in Animals.Values) animal.Ticks = 0;
        }

        private static Vector3 Read(object float3) => new Vector3((float)_x!.GetValue(float3), (float)_y!.GetValue(float3), (float)_z!.GetValue(float3));

        private static object Make(float x, float y, float z) => Activator.CreateInstance(_float3!, x, y, z);

        private static bool Near(Vector3 a, Vector3 b, float tolerance) =>
            Math.Abs(a.x - b.x) <= tolerance && Math.Abs(a.y - b.y) <= tolerance && Math.Abs(a.z - b.z) <= tolerance;

        private static void Fail(string what, Exception ex)
        {
            if (_failures++ < 5) FrameworkMod.Log.Error(what + ex.Message);
        }
    }
}
