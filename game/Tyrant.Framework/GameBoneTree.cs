using System;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Tyrant.Framework.Core;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// The game's virtual bone tree (one per animal, native memory; VLib.VirtualValueTransformTree), by reflection: the repo has
    /// no game assemblies. The game fills a tree once and frees all of it together with the animal's skeleton, so what is found
    /// in a tree holds for as long as <see cref="Exists"/> says so.
    /// </summary>
    internal static class GameBoneTree
    {
        private static Type? _animal;
        private static PropertyInfo? _native, _valueCopy, _transformTree, _transformId;
        private static FieldInfo? _skeleton;
        private static MethodInfo? _tryGet, _tryGetBone;
        private static object? _rootBone;
        private static Func<object, bool>? _exists;
        private static ReadVector? _readPosition, _readScale;
        private static Action<object, float, float, float>? _writePosition, _writeScale;
        private static Func<object, IntPtr>? _matrix;
        private static readonly object?[] Lookup = new object?[2];

        /// <summary>True while bones are reached through their matrix in memory; false: through the game's properties (<see cref="Grow"/>).</summary>
        public static bool Direct => _matrix != null;

        /// <summary>False when the game no longer has what is needed.</summary>
        public static bool Find()
        {
            _animal = AccessTools.TypeByName("PrehistoricKingdom.Animal");
            _native = _animal == null ? null : AccessTools.Property(_animal, "Native");
            _valueCopy = _native == null ? null : AccessTools.Property(_native.PropertyType, "ValueCopy");
            _skeleton = _valueCopy == null ? null : AccessTools.Field(_valueCopy.PropertyType, "skeleton");
            _transformTree = _skeleton == null ? null : AccessTools.Property(_skeleton.FieldType, "TransformTree");
            var bone = AccessTools.TypeByName("VLib.VirtualValueTransform");
            var exists = _transformTree == null ? null : AccessTools.Property(_transformTree.PropertyType, "IsCreated");
            if (bone == null || exists == null) return false;
            _tryGet = AccessTools.Method(_transformTree!.PropertyType, "TryGetTransformUNSAFE", new[] { typeof(Transform), bone.MakeByRefType() });
            _transformId = AccessTools.Property(bone, "TransformID");
            var position = AccessTools.Property(bone, "localPosition");
            var scale = AccessTools.Property(bone, "localScale");
            var number = position?.PropertyType;
            var (x, y, z) = number == null ? (null, null, null) : (AccessTools.Field(number, "x"), AccessTools.Field(number, "y"), AccessTools.Field(number, "z"));
            if (_tryGet == null || _transformId == null || x == null || y == null || z == null || scale?.PropertyType != number) return false;
            FindRoot(bone);
            try
            {
                _exists = CompiledAccess.Getter<bool>(exists);
                _readPosition = CompiledAccess.VectorReader(position!, x, y, z);
                _readScale = CompiledAccess.VectorReader(scale!, x, y, z);
                _writePosition = CompiledAccess.VectorWriter(position!);
                _writeScale = CompiledAccess.VectorWriter(scale!);
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Warning("The game's bone tree cannot be used: " + ex.GetBaseException().Message);
                return false;
            }
            try
            {
                _matrix = MatrixGetter(bone, AccessTools.Property(bone, "LocalMatrixRef"));
            }
            catch (Exception ex)
            {
                UseProperties(ex.GetBaseException().Message);
            }
            return true;
        }

        private static void FindRoot(Type bone)
        {
            var names = AccessTools.TypeByName("AnimalsV2.Internal.Systems.Animation.Enum.AnimalBone");
            if (names == null || !Enum.IsDefined(names, "Root")) return;
            _tryGetBone = AccessTools.Method(_skeleton!.FieldType, "TryGetBoneTransform", new[] { names, bone.MakeByRefType() });
            _rootBone = Enum.Parse(names, "Root");
        }

        /// <summary>Where "ref float4x4 LocalMatrixRef" points: the tree's own native memory, which no garbage collection moves.</summary>
        private static Func<object, IntPtr> MatrixGetter(Type bone, PropertyInfo? property)
        {
            var getter = property?.GetGetMethod(true);
            if (getter == null || !getter.ReturnType.IsByRef || !bone.IsValueType) throw new MissingMemberException(bone.FullName, "LocalMatrixRef");
            var method = new DynamicMethod("Tyrant_BoneMatrix", typeof(IntPtr), new[] { typeof(object) }, typeof(GameBoneTree).Module, skipVisibility: true);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Unbox, bone);
            il.Emit(OpCodes.Call, getter);
            il.Emit(OpCodes.Conv_I);
            il.Emit(OpCodes.Ret);
            return (Func<object, IntPtr>)method.CreateDelegate(typeof(Func<object, IntPtr>));
        }

        private static void UseProperties(string why)
        {
            _matrix = null;
            FrameworkMod.Log.Msg("Rig edits use the slower way to reach the game's bone tree: " + why + ".");
        }

        /// <summary>The animal's tree as it is now; null when it has none yet.</summary>
        public static object? Of(Component animal, out object? skeleton)
        {
            skeleton = null;
            if (!_animal!.IsInstanceOfType(animal)) return null;
            var native = _native!.GetValue(animal, null);
            skeleton = _skeleton!.GetValue(_valueCopy!.GetValue(native, null));
            var tree = _transformTree!.GetValue(skeleton, null);
            return tree != null && Exists(tree) ? tree : null;
        }

        public static bool Exists(object tree) => _exists!(tree);

        /// <summary>The bone in this tree (a boxed handle); null when the tree does not have it.</summary>
        public static object? Bone(object tree, Transform transform)
        {
            Lookup[0] = transform;
            Lookup[1] = null;
            try
            {
                return (bool)_tryGet!.Invoke(tree, Lookup) ? Lookup[1] : null;
            }
            finally { Lookup[0] = Lookup[1] = null; }
        }

        /// <summary>The instance id of the skeleton's root bone, which the game's ground contact sets; 0: not known.</summary>
        public static int RootId(object skeleton)
        {
            if (_tryGetBone == null) return 0;
            Lookup[0] = _rootBone;
            Lookup[1] = null;
            try
            {
                return (bool)_tryGetBone.Invoke(skeleton, Lookup) && Lookup[1] != null ? (int)_transformId!.GetValue(Lookup[1], null) : 0;
            }
            finally { Lookup[0] = Lookup[1] = null; }
        }

        /// <summary>
        /// The bone's local matrix in memory (<see cref="RigBone.Matrix"/>). Zero, and no longer <see cref="Direct"/>, when it does
        /// not hold what the game's own properties say: the game changed, and nothing may be written there.
        /// </summary>
        public static unsafe IntPtr Matrix(object bone)
        {
            if (_matrix == null) return IntPtr.Zero;
            var matrix = _matrix(bone);
            if (matrix != IntPtr.Zero)
            {
                var m = (float*)matrix;
                _readPosition!(bone, out var x, out var y, out var z);
                _readScale!(bone, out var sx, out var sy, out var sz);
                if (m[12] == x && m[13] == y && m[14] == z
                    && CompiledAccess.Landed(new RigVector3(Math.Abs(sx), Math.Abs(sy), Math.Abs(sz)), RigBone.ScaleOf(m))) return matrix;
            }
            UseProperties("a bone's matrix is not where it was expected");
            return IntPtr.Zero;
        }

        /// <summary><see cref="RigBone.Grow"/> through the game's properties, for when bones are not reached directly.</summary>
        public static void Grow(object bone, ref RigBone edit)
        {
            _readPosition!(bone, out var x, out var y, out var z);
            var position = new RigVector3(x, y, z);
            if (edit.GrownPosition(ref position)) _writePosition!(bone, position.X, position.Y, position.Z);
            if (edit.MoveOnly) return;
            _readScale!(bone, out x, out y, out z);
            var scale = new RigVector3(x, y, z);
            if (edit.GrownScale(ref scale)) _writeScale!(bone, scale.X, scale.Y, scale.Z);
        }
    }
}
