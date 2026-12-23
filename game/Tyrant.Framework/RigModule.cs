using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
    /// The bones are kept in <see cref="RigBatch"/>; what is done to one is in <see cref="RigBone"/>.
    /// </summary>
    internal static class RigModule
    {
        private sealed class Animal : RigBatch.Part
        {
            public Component Owner = null!;
            public ModelSet From = null!; // whose edit it is
            public bool Complete = true; // false: a bone of the edit was not found, so it is looked for again
            public int Moved; // bones that are only moved
            public object? Tree; // the game's bone tree its bones were last searched in
            public object?[] InTree = Array.Empty<object?>(); // per bone: its handle in that tree
            public int Unlisted; // bones that tree does not have
        }

        private static readonly List<Animal> Animals = new List<Animal>();
        private static readonly Dictionary<int, Animal> ByOwner = new Dictionary<int, Animal>();
        private static readonly HashSet<string> Missing = new HashSet<string>(StringComparer.Ordinal);
        private static readonly RigBatch Batch = new RigBatch();
        private static bool _changed; // Animals is not what is in Batch
        private static readonly long[] StepTicks = new long[3];
        private static int _timedFrames;
        private static bool _patched;
        private static int _failures;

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
            if (growth != null && GameBoneTree.Find()) harmony.Patch(growth, postfix: new HarmonyMethod(typeof(RigModule), nameof(AfterGrowth)));
            else FrameworkMod.Log.Warning("Rig edits on bones the game's growth sets are off: the game's bone tree was not found (game updated?).");
            _patched = true;
        }

        /// <summary>The model set whose rig edit the animal wears (null: none); called whenever its model is chosen (spawn, skin change).</summary>
        public static void Set(object animal, ModelSet? from)
        {
            var rig = from?.Rig;
            if (Animals.Count == 0 && (rig == null || rig.Count == 0)) return;
            if (!(animal is Component owner) || owner == null) return;
            var id = owner.GetInstanceID();
            if (ByOwner.TryGetValue(id, out var previous))
            {
                // The same visual setup can run repeatedly. Preserve the last pose so a move is not
                // applied twice to a bone the animator did not reset. Rebind if the skeleton was replaced.
                if (ReferenceEquals(previous.Owner, owner) && ReferenceEquals(previous.From.Rig, rig)
                    && previous.Complete && StillBound(previous)) return;
                ByOwner.Remove(id);
                Animals.Remove(previous);
                _changed = true;
            }
            if (from == null || rig == null || rig.Count == 0) return;
            var byName = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var t in owner.GetComponentsInChildren<Transform>(true))
            {
                var name = t.name;
                if (!byName.ContainsKey(name)) byName[name] = t;
            }
            var entry = new Animal { Owner = owner, From = from };
            var (transforms, bones) = (new List<Transform>(rig.Count), new List<RigBone>(rig.Count));
            foreach (var pair in rig)
            {
                var bone = new RigBone(pair.Value);
                if (bone.MoveOnly && pair.Value.Move == RigVector3.Zero) continue;
                if (byName.TryGetValue(pair.Key, out var t))
                {
                    transforms.Add(t);
                    bones.Add(bone);
                    if (bone.MoveOnly) entry.Moved++;
                    continue;
                }
                entry.Complete = false;
                if (Missing.Add(pair.Key)) FrameworkMod.Log.Warning($"Rig edit bone '{pair.Key}' is not on {owner.name}; it is skipped (game updated?).");
            }
            if (bones.Count == 0) return;
            entry.Transforms = transforms.ToArray();
            entry.Fresh = bones.ToArray();
            entry.InTree = new object?[bones.Count];
            Animals.Add(entry);
            ByOwner[id] = entry;
            _changed = true;
        }

        private static bool StillBound(Animal animal)
        {
            var root = animal.Owner.transform;
            foreach (var bone in animal.Transforms)
                if (bone == null || !bone.IsChildOf(root)) return false;
            return true;
        }

        // ---- step 1: on the animator's values ----

        public static void AfterAnimation()
        {
            if (Animals.Count == 0 && !_changed) return;
            var start = Begin();
            try
            {
                _timedFrames++;
                ForgetRemoved();
                if (_changed)
                {
                    Batch.Fill(Animals);
                    Batch.ListTreeBones(Animals);
                    _changed = false;
                }
                Batch.Animate();
            }
            catch (Exception ex)
            {
                Fail("Rig edits failed this frame: ", ex);
            }
            finally { End(0, start); }
        }

        private static void ForgetRemoved()
        {
            for (var i = Animals.Count - 1; i >= 0; i--)
            {
                if (Animals[i].Owner != null) continue;
                Animals.RemoveAt(i);
                _changed = true;
            }
            if (!_changed || ByOwner.Count == Animals.Count) return;
            foreach (var id in ByOwner.Where(p => p.Value.Owner == null).Select(p => p.Key).ToList()) ByOwner.Remove(id);
        }

        // ---- step 2: on the growth job's values, in the game's tree ----

        public static void AfterGrowth()
        {
            if (Animals.Count == 0) return;
            var start = Begin();
            try
            {
                // Every frame, right before the memory is used: a removed or respawned animal's tree is freed. An animal that
                // came or went since step 1 changes the list too; one that came has no part of the block yet.
                var relist = _changed;
                foreach (var animal in Animals)
                {
                    if (animal.Start < 0 || animal.Tree != null && GameBoneTree.Exists(animal.Tree)) continue;
                    relist = true;
                    try
                    {
                        SearchTree(animal);
                    }
                    catch (Exception ex)
                    {
                        LeaveTree(animal);
                        Fail("Rig edits on growth bones failed for an animal this frame: ", ex);
                    }
                }
                if (GameBoneTree.Direct)
                {
                    if (relist) Batch.ListTreeBones(Animals);
                    Batch.Grow();
                    return;
                }
                foreach (var animal in Animals)
                    for (var i = 0; animal.Start >= 0 && i < animal.InTree.Length; i++)
                        if (animal.InTree[i] is { } bone) GameBoneTree.Grow(bone, ref Batch[animal.Start + i]);
            }
            catch (Exception ex)
            {
                Fail("Rig edits on growth bones failed this frame: ", ex);
            }
            finally { End(1, start); }
        }

        private static void LeaveTree(Animal animal)
        {
            animal.Tree = null;
            animal.Unlisted = 0;
            Array.Clear(animal.InTree, 0, animal.InTree.Length);
            for (var i = 0; i < animal.InTree.Length; i++) Batch[animal.Start + i].Matrix = IntPtr.Zero;
        }

        /// <summary>
        /// Finds the animal's bones in the tree it has now. The tree does not have all of them (HeadIK, eyelids, fingers…); as it
        /// is never added to, they are not searched for again until the animal gets another tree.
        /// </summary>
        private static void SearchTree(Animal animal)
        {
            LeaveTree(animal);
            if (animal.Owner == null || GameBoneTree.Of(animal.Owner, out var skeleton) is not { } tree) return;
            var root = GameBoneTree.RootId(skeleton!);
            for (var i = 0; i < animal.InTree.Length; i++)
            {
                var transform = animal.Transforms[i];
                if (transform == null) continue;
                var bone = GameBoneTree.Bone(tree, transform);
                if (bone == null) animal.Unlisted++;
                else if (root == 0 || transform.GetInstanceID() != root) // never the root: the game's ground contact sets it
                {
                    animal.InTree[i] = bone;
                    Batch[animal.Start + i].Matrix = GameBoneTree.Matrix(bone);
                }
            }
            animal.Tree = tree;
        }

        // ---- step 3: after the write-back, what each bone ends the frame as ----

        public static void AfterWriteBack()
        {
            if (Batch.Count == 0) return;
            var start = Begin();
            try
            {
                Batch.Finish();
            }
            catch (Exception ex)
            {
                Fail("Rig edits failed this frame: ", ex);
            }
            finally { End(2, start); }
        }

        // ---- for the performance report ----

        private static long Begin()
        {
            PerformanceModule.Enter(CostPart.Rigs);
            return PerformanceModule.IsOn ? Stopwatch.GetTimestamp() : 0;
        }

        private static void End(int step, long start)
        {
            if (start != 0) StepTicks[step] += Stopwatch.GetTimestamp() - start;
            PerformanceModule.Leave();
        }

        /// <summary>Whose rig edits took how long per frame since <see cref="RestartCosts"/>; null when no animal has one.</summary>
        public static RigCosts? Costs()
        {
            if (Animals.Count == 0 || _timedFrames == 0) return null;
            var ms = 1000.0 / Stopwatch.Frequency / _timedFrames;
            var costs = new RigCosts { AnimationMs = StepTicks[0] * ms, GrowthMs = StepTicks[1] * ms, FinalMs = StepTicks[2] * ms };
            foreach (var animal in Animals)
                if (animal.Owner != null) costs.Add(animal.From.ModId, animal.From.Target, animal.InTree.Length, animal.Moved, animal.Unlisted);
            return costs;
        }

        public static void RestartCosts()
        {
            _timedFrames = 0;
            Array.Clear(StepTicks, 0, StepTicks.Length);
        }

        private static void Fail(string what, Exception ex)
        {
            if (_failures++ < 5) FrameworkMod.Log.Error(what + ex.Message);
        }
    }
}
