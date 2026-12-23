using System;
using System.Collections.Generic;
using Tyrant.Framework.Core;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Jobs;

namespace Tyrant.Framework
{
    /// <summary>
    /// The edited bones of all animals in one block of memory (<see cref="RigBone"/>), worked on by Unity's job threads. Each
    /// step is waited for, so nothing runs on the block or the animals between steps.
    /// </summary>
    internal sealed unsafe class RigBatch
    {
        /// <summary>One animal's part of the block. <see cref="Fresh"/> holds its bones until they are in it.</summary>
        internal class Part
        {
            public Transform[] Transforms = Array.Empty<Transform>();
            public RigBone[]? Fresh;
            public int Start = -1;
        }

        private const int BonesAtOnce = 64;

        private RigBone* _bones;
        private int* _inTree; // which of them the game's bone trees have
        private int _count, _inTreeCount;
        private TransformAccessArray _transforms;

        public int Count => _count;

        public ref RigBone this[int index] => ref _bones[index];

        /// <summary>Makes the block anew from these animals; bones that were in it keep their state.</summary>
        public void Fill<T>(List<T> parts) where T : Part
        {
            var count = 0;
            foreach (var part in parts) count += part.Transforms.Length;
            var transforms = new Transform[count];
            var at = 0;
            foreach (var part in parts)
            {
                part.Transforms.CopyTo(transforms, at);
                at += part.Transforms.Length;
            }
            // Unity's list first: if that fails, the block and the animals' places in it are still as they were.
            var list = count == 0 ? default : new TransformAccessArray(transforms);
            var bones = count == 0 ? null : (RigBone*)UnsafeUtility.Malloc((long)count * sizeof(RigBone), 16, Allocator.Persistent);
            at = 0;
            foreach (var part in parts)
            {
                for (var i = 0; i < part.Transforms.Length; i++) bones[at + i] = part.Fresh != null ? part.Fresh[i] : _bones[part.Start + i];
                part.Fresh = null;
                part.Start = at;
                at += part.Transforms.Length;
            }
            if (_transforms.isCreated) _transforms.Dispose();
            _transforms = list;
            Free(ref _bones);
            Free(ref _inTree);
            if (count > 0) _inTree = (int*)UnsafeUtility.Malloc((long)count * sizeof(int), 16, Allocator.Persistent);
            _bones = bones;
            _count = count;
            _inTreeCount = 0;
        }

        /// <summary>After a <see cref="RigBone.Matrix"/> changed: only these animals' bones that have one are worked on in <see cref="Grow"/>.</summary>
        public void ListTreeBones<T>(List<T> parts) where T : Part
        {
            _inTreeCount = 0;
            foreach (var part in parts)
                for (var i = 0; part.Start >= 0 && i < part.Transforms.Length; i++)
                    if (_bones[part.Start + i].Matrix != IntPtr.Zero) _inTree[_inTreeCount++] = part.Start + i;
        }

        /// <summary>Step 1: the edit goes onto what the animator wrote.</summary>
        public void Animate()
        {
            if (_count > 0) new AnimateJob { Bones = _bones }.Schedule(_transforms).Complete();
        }

        /// <summary>Step 2: the edit goes onto what growth wrote, in the game's bone trees.</summary>
        public void Grow()
        {
            if (_inTreeCount > 0) new GrowJob { Bones = _bones, InTree = _inTree }.Schedule(_inTreeCount, BonesAtOnce).Complete();
        }

        /// <summary>Step 3: what each bone ends the frame as.</summary>
        public void Finish()
        {
            if (_count > 0) new FinishJob { Bones = _bones }.ScheduleReadOnly(_transforms, BonesAtOnce).Complete();
        }

        private static void Free<T>(ref T* memory) where T : unmanaged
        {
            if (memory != null) UnsafeUtility.Free(memory, Allocator.Persistent);
            memory = null;
        }

        private struct AnimateJob : IJobParallelForTransform
        {
            [NativeDisableUnsafePtrRestriction] public RigBone* Bones;

            public void Execute(int index, TransformAccess transform)
            {
                if (!transform.isValid) return; // the animal was removed in this frame
                ref var bone = ref Bones[index];
                if (bone.MoveOnly)
                {
                    var moved = Of(transform.localPosition);
                    if (bone.Animated(ref moved)) transform.localPosition = Of(moved);
                    return;
                }
                transform.GetLocalPositionAndRotation(out var p, out var r);
                var (position, rotation, scale) = (Of(p), new RigQuaternion(r.x, r.y, r.z, r.w), Of(transform.localScale));
                if (!bone.Animated(ref position, ref rotation, ref scale)) return;
                transform.SetLocalPositionAndRotation(Of(position), new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W));
                transform.localScale = Of(scale);
            }
        }

        private struct GrowJob : IJobParallelFor
        {
            [NativeDisableUnsafePtrRestriction] public RigBone* Bones;
            [NativeDisableUnsafePtrRestriction] public int* InTree;

            public void Execute(int index) => Bones[InTree[index]].Grow();
        }

        private struct FinishJob : IJobParallelForTransform
        {
            [NativeDisableUnsafePtrRestriction] public RigBone* Bones;

            public void Execute(int index, TransformAccess transform)
            {
                if (!transform.isValid) return;
                ref var bone = ref Bones[index];
                if (bone.MoveOnly)
                {
                    bone.Final(Of(transform.localPosition));
                    return;
                }
                transform.GetLocalPositionAndRotation(out var p, out var r);
                bone.Final(Of(p), new RigQuaternion(r.x, r.y, r.z, r.w), Of(transform.localScale));
            }
        }

        private static RigVector3 Of(Vector3 v) => new RigVector3(v.x, v.y, v.z);

        private static Vector3 Of(RigVector3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
