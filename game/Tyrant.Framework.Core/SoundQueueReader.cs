using System;
using System.Collections.Generic;
using System.Reflection;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// Finds the animal a new sound belongs to in the game's queue of animal sounds (AudioManager.AnimalAudioEvents, a VList of
    /// AnimalAudioEvent). Members are looked up once, as fields or properties: isPlaying became a property in December 2026.
    /// It runs for every replaced sound an animal makes, so a queue it cannot read is given up on and said once.
    /// </summary>
    public sealed class SoundQueueReader
    {
        private readonly List<SoundQueueEntry> _queue = new List<SoundQueueEntry>();
        private readonly List<object?> _entries = new List<object?>();
        private MemberInfo? _count, _playing, _instance, _data, _animal, _handle, _path;
        private FieldInfo? _items;
        private Type? _list, _entry;
        private bool _off;
        private string? _problem;

        /// <summary>What it could not find in the game, given once; null when there is nothing to say.</summary>
        public string? TakeProblem()
        {
            var problem = _problem;
            _problem = null;
            return problem;
        }

        /// <summary>The animal of the entry <see cref="SoundOwners.Match"/> picks; null when none is it.</summary>
        public object? AnimalOf(object list, IntPtr instance, string path)
        {
            if (_off || !ReadsList(list.GetType()) || !(_items!.GetValue(list) is Array items)) return null;
            var count = Math.Min((int)Members.Read(_count!, list)!, items.Length);
            _queue.Clear();
            _entries.Clear();
            for (var i = 0; i < count; i++)
            {
                var entry = items.GetValue(i);
                _entries.Add(entry);
                if (entry == null)
                {
                    _queue.Add(default);
                    continue;
                }
                if (!ReadsEntry(entry.GetType())) return null;
                var inst = Members.Read(_instance!, entry);
                var held = inst != null && Member(ref _handle, inst.GetType(), "handle") is { } handle && Members.Read(handle, inst) is IntPtr value ? value : IntPtr.Zero;
                if (held != IntPtr.Zero && held == instance) // the current game: found, and the rest need not be read
                {
                    _entries.Clear();
                    return Members.Read(_animal!, entry);
                }
                var data = Members.Read(_data!, entry);
                _queue.Add(new SoundQueueEntry(Members.Read(_playing!, entry) is true, held,
                    data != null && Member(ref _path, data.GetType(), "AudioEvent") is { } name ? Members.Read(name, data) as string : null));
            }
            var index = SoundOwners.Match(_queue, instance, path);
            var animal = index < 0 ? null : Members.Read(_animal!, _entries[index]!);
            _entries.Clear(); // holds no animal between sounds
            return animal;
        }

        private bool ReadsList(Type type)
        {
            if (_list == type) return true;
            _count = Members.Find(type, "Count");
            _items = null;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (field.FieldType.IsArray) { _items = field; break; }
            if (_count == null || Members.TypeOf(_count) != typeof(int) || _items == null) return GiveUp(type, "Count and its items");
            _list = type;
            return true;
        }

        private bool ReadsEntry(Type type)
        {
            if (_entry == type) return true;
            _playing = Members.Find(type, "isPlaying");
            _instance = Members.Find(type, "eventInst");
            _data = Members.Find(type, "eventData");
            _animal = Members.Find(type, "animal");
            var missing = new List<string>();
            if (_playing == null) missing.Add("isPlaying");
            if (_instance == null) missing.Add("eventInst");
            if (_data == null) missing.Add("eventData");
            if (_animal == null) missing.Add("animal");
            if (missing.Count > 0) return GiveUp(type, string.Join(", ", missing));
            _entry = type;
            return true;
        }

        private MemberInfo? Member(ref MemberInfo? member, Type type, string name) =>
            member != null || _off ? member : (member = Members.Find(type, name)) ?? Missing(type, name);

        private MemberInfo? Missing(Type type, string name)
        {
            GiveUp(type, name);
            return null;
        }

        private bool GiveUp(Type type, string missing)
        {
            _off = true;
            _problem = $"{type.Name}: {missing} not found (game updated?)";
            return false;
        }
    }
}
