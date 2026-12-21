using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class SoundQueueReaderTests
{
    // Shaped like the game's types: VList<T>, FMOD's EventInstance, AnimalAudioData, and AnimalAudioEvent before and since December 2026.
    private sealed class VList<T>(params T[] items)
    {
        private readonly T[] internalArray = [.. items, default!, default!]; // longer than what is in use
        public T[] ArrayUnsafe => internalArray;
        public int Count => items.Length;
    }

    private struct EventInstance
    {
        public IntPtr handle;
    }

    private sealed class AudioData
    {
        public string? AudioEvent;
    }

    private struct FlagEvent
    {
        private byte flags;
        public object? animal;
        public AudioData? eventData;
        public EventInstance eventInst;
        public bool isPlaying { readonly get => (flags & 1) != 0; set => flags = (byte)(value ? flags | 1 : flags & -2); }
    }

    private struct FieldEvent
    {
        public bool isPlaying;
        public object? animal;
        public AudioData? eventData;
        public EventInstance eventInst;
    }

    private struct UnknownEvent
    {
        public object? animal;
    }

    private static EventInstance Inst(long handle) => new() { handle = (IntPtr)handle };

    [Fact]
    public void The_current_games_queue_gives_the_animal_of_a_new_sound()
    {
        var queue = new VList<FlagEvent>(
            new FlagEvent { animal = "Triceratops", eventInst = Inst(9), eventData = new AudioData { AudioEvent = "event:/Call" }, isPlaying = true },
            new FlagEvent { animal = "Baryonyx", eventInst = Inst(55), eventData = new AudioData { AudioEvent = "event:/Call" } });

        Assert.Equal("Baryonyx", new SoundQueueReader().AnimalOf(queue, (IntPtr)55, "event:/Call"));
        Assert.Null(new SoundQueueReader().AnimalOf(queue, (IntPtr)77, "event:/Call"));
    }

    [Fact]
    public void An_older_games_queue_gives_the_playing_entry_without_an_instance()
    {
        var queue = new VList<FieldEvent>(
            new FieldEvent { animal = "Triceratops", eventInst = Inst(9), eventData = new AudioData { AudioEvent = "event:/Call" }, isPlaying = true },
            new FieldEvent { animal = "Baryonyx", eventData = new AudioData { AudioEvent = "event:/Call" }, isPlaying = true });

        Assert.Equal("Baryonyx", new SoundQueueReader().AnimalOf(queue, (IntPtr)55, "event:/Call"));
    }

    [Fact]
    public void A_queue_it_cannot_read_is_said_once()
    {
        var reader = new SoundQueueReader();
        var queue = new VList<UnknownEvent>(new UnknownEvent { animal = "Baryonyx" });

        Assert.Null(reader.AnimalOf(queue, (IntPtr)55, "event:/Call"));
        Assert.Contains("eventInst", reader.TakeProblem());
        Assert.Null(reader.AnimalOf(queue, (IntPtr)56, "event:/Call"));
        Assert.Null(reader.TakeProblem());
    }

    [Fact]
    public void An_empty_queue_has_no_animal_and_no_problem()
    {
        var reader = new SoundQueueReader();

        Assert.Null(reader.AnimalOf(new VList<FlagEvent>(), (IntPtr)55, "event:/Call"));
        Assert.Null(reader.TakeProblem());
    }
}
