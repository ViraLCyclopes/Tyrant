using System;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// One edited bone of one animal with all that the three steps of a frame need, as plain memory: the framework keeps every
    /// edited bone in one block and lets the game's other threads work through it. As objects of their own the bones cost
    /// several times as much in a big park: nearly all of that was waiting for memory, not work.
    /// </summary>
    public struct RigBone
    {
        private const float SamePosition = 1e-6f;
        private const float SameScale = 1e-4f; // the game keeps the scale inside a matrix, so it comes back rounded

        public readonly RigOffset Offset;

        /// <summary>The edit neither turns nor scales the bone (<see cref="RigBoneState.IsTranslation"/>): less to do.</summary>
        public readonly bool MoveOnly;

        private RigBoneState _state;
        private RigVector3 _copiedPosition, _copiedScale; // what the game copies into its bone tree this frame

        /// <summary>
        /// The bone's local matrix in the game's bone tree: 16 floats, one column after the other. Zero when the tree does not
        /// have the bone. Only valid while the tree exists.
        /// </summary>
        public IntPtr Matrix;

        public RigBone(RigOffset offset)
        {
            Offset = offset;
            MoveOnly = RigBoneState.IsTranslation(offset);
            _state = default;
            _copiedPosition = _copiedScale = default;
            Matrix = IntPtr.Zero;
        }

        // ---- step 1: on the animator's values, before the game copies them ----

        /// <summary>For a bone that is <see cref="MoveOnly"/>. True when the position must be written.</summary>
        public bool Animated(ref RigVector3 position)
        {
            var write = _state.ComposeTranslation(Offset.Move, ref position);
            _copiedPosition = position;
            return write;
        }

        /// <summary>True when the values must be written.</summary>
        public bool Animated(ref RigVector3 position, ref RigQuaternion rotation, ref RigVector3 scale)
        {
            var write = _state.Compose(Offset, ref position, ref rotation, ref scale);
            _copiedPosition = position;
            _copiedScale = scale;
            return write;
        }

        // ---- step 2: on the growth job's values, in the game's tree ----

        /// <summary>
        /// True (with the edit on it) when growth wrote over the position step 1 left. A bone growth left alone has its edit.
        /// </summary>
        public bool GrownPosition(ref RigVector3 position)
        {
            if (Near(position, _copiedPosition, SamePosition)) return false;
            position = Offset.Move + (MoveOnly ? position : Offset.Rotate.Rotate(Offset.Scale * position));
            return true;
        }

        /// <summary>
        /// As <see cref="GrownPosition"/>, for a bone that is not <see cref="MoveOnly"/>. Signs are left out: a mirrored matrix
        /// does not say which axis is mirrored.
        /// </summary>
        public bool GrownScale(ref RigVector3 scale)
        {
            if (Near(Size(scale), Size(_copiedScale), SameScale)) return false;
            scale = Offset.Scale * scale;
            return true;
        }

        /// <summary>Step 2 in <see cref="Matrix"/>; nothing without one.</summary>
        public unsafe void Grow()
        {
            var m = (float*)Matrix;
            if (m == null) return;
            var position = new RigVector3(m[12], m[13], m[14]);
            if (GrownPosition(ref position)) (m[12], m[13], m[14]) = (position.X, position.Y, position.Z);
            if (MoveOnly) return;
            var scale = ScaleOf(m);
            if (!GrownScale(ref scale)) return;
            Stretch(m, Offset.Scale.X);
            Stretch(m + 4, Offset.Scale.Y);
            Stretch(m + 8, Offset.Scale.Z);
        }

        /// <summary>A matrix's scale without its signs: how long its columns are.</summary>
        public static unsafe RigVector3 ScaleOf(float* m) => new RigVector3(Length(m), Length(m + 4), Length(m + 8));

        // ---- step 3: what the bone ends the frame as ----

        public void Final(RigVector3 position) => _state.NoteFinalPosition(position);

        public void Final(RigVector3 position, RigQuaternion rotation, RigVector3 scale) => _state.NoteFinal(position, rotation, scale);

        private static unsafe float Length(float* column) => new RigVector3(column[0], column[1], column[2]).Length();

        private static unsafe void Stretch(float* column, float by)
        {
            column[0] *= by;
            column[1] *= by;
            column[2] *= by;
        }

        private static RigVector3 Size(RigVector3 v) => new RigVector3(Math.Abs(v.X), Math.Abs(v.Y), Math.Abs(v.Z));

        private static bool Near(RigVector3 a, RigVector3 b, float tolerance) =>
            Math.Abs(a.X - b.X) <= tolerance && Math.Abs(a.Y - b.Y) <= tolerance && Math.Abs(a.Z - b.Z) <= tolerance;
    }
}
