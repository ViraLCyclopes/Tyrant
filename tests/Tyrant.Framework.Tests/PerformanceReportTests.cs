using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class PerformanceReportTests
{
    private static string TempDir() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"))).FullName;

    // ---- the switch ----

    [Fact]
    public void The_report_is_off_until_it_is_switched_on()
    {
        var dir = TempDir();
        Assert.False(PerformanceSwitch.IsOn(dir));

        PerformanceSwitch.Set(dir, true);
        Assert.True(PerformanceSwitch.IsOn(dir));

        PerformanceSwitch.Set(dir, false);
        Assert.False(PerformanceSwitch.IsOn(dir));
    }

    [Fact]
    public void Switching_it_to_what_it_already_is_does_nothing()
    {
        var dir = TempDir();
        PerformanceSwitch.Set(dir, false);
        PerformanceSwitch.Set(dir, true);
        PerformanceSwitch.Set(dir, true);

        Assert.True(PerformanceSwitch.IsOn(dir));
    }

    // ---- the time of Tyrant's own code ----

    /// <summary>A clock of 1000 ticks a second that only moves when told to.</summary>
    private sealed class Clock
    {
        public long Now;
        public CostMeter Meter() => new CostMeter(() => Now, 1000) { On = true };
    }

    [Fact]
    public void Time_is_counted_for_the_part_that_spent_it()
    {
        var clock = new Clock();
        var meter = clock.Meter();

        meter.Enter(CostPart.Rigs);
        clock.Now += 3;
        meter.Leave();
        clock.Now += 50; // the game's own work
        meter.Enter(CostPart.Looks);
        clock.Now += 2;
        meter.Leave();

        var frame = meter.TakeFrame();
        Assert.Equal(3, frame[(int)CostPart.Rigs]);
        Assert.Equal(2, frame[(int)CostPart.Looks]);
        Assert.Equal(0, frame[(int)CostPart.Animals]);
    }

    [Fact]
    public void A_part_inside_another_is_counted_once()
    {
        var clock = new Clock();
        var meter = clock.Meter();

        meter.Enter(CostPart.Update);
        clock.Now += 1;
        meter.Enter(CostPart.Looks);
        clock.Now += 10;
        meter.Leave();
        clock.Now += 2;
        meter.Leave();

        var frame = meter.TakeFrame();
        Assert.Equal(3, frame[(int)CostPart.Update]);
        Assert.Equal(10, frame[(int)CostPart.Looks]);
    }

    [Fact]
    public void Each_frame_starts_from_zero()
    {
        var clock = new Clock();
        var meter = clock.Meter();
        meter.Enter(CostPart.Rigs);
        clock.Now += 3;
        meter.Leave();
        meter.TakeFrame();

        Assert.All(meter.TakeFrame(), ms => Assert.Equal(0, ms));
    }

    [Fact]
    public void Work_on_another_thread_is_left_out_and_disturbs_nothing()
    {
        var clock = new Clock();
        var meter = clock.Meter();

        meter.Enter(CostPart.Rigs);
        var other = new Thread(() =>
        {
            meter.Enter(CostPart.Sounds);
            clock.Now += 5;
        });
        other.Start();
        other.Join();
        clock.Now += 1;
        meter.Leave();

        var frame = meter.TakeFrame();
        Assert.Equal(6, frame[(int)CostPart.Rigs]);
        Assert.Equal(0, frame[(int)CostPart.Sounds]);
    }

    [Fact]
    public void A_meter_that_is_off_never_reads_the_clock()
    {
        var meter = new CostMeter(() => throw new InvalidOperationException("read"), 1000);

        meter.Enter(CostPart.Rigs);
        meter.Leave();

        Assert.All(meter.TakeFrame(), ms => Assert.Equal(0, ms));
    }

    // ---- the text ----

    private static double[] Own(double update = 0, double rigs = 0, double animals = 0, double looks = 0)
    {
        var parts = new double[CostMeter.Parts];
        parts[(int)CostPart.Update] = update;
        parts[(int)CostPart.Rigs] = rigs;
        parts[(int)CostPart.Animals] = animals;
        parts[(int)CostPart.Looks] = looks;
        return parts;
    }

    private static PerformanceNumbers Numbers() => new PerformanceNumbers
    {
        CardMb = 8192, GameBytes = 6144L << 20, AllowedBytes = 7168L << 20, ModTextureBytes = 2048L << 20, ModTextures = 61,
        Animals = 84, ModSpeciesAnimals = 12, ModSpecies = 3, ModSkinAnimals = 9,
    };

    [Fact]
    public void A_report_is_due_after_a_minute_of_frames()
    {
        var report = new PerformanceReport();
        for (var i = 0; i < 59; i++) report.AddFrame(1, Own());
        Assert.False(report.Due);

        report.AddFrame(1, Own());
        Assert.True(report.Due);

        report.Restart();
        Assert.False(report.Due);
    }

    [Fact]
    public void Frames_per_second_and_the_worst_frame_are_named()
    {
        var report = new PerformanceReport();
        for (var i = 0; i < 40; i++) report.AddFrame(0.02, Own());
        report.AddFrame(0.2, Own(animals: 150)); // 41 frames in one second

        var text = string.Join("\n", report.Lines(Numbers()));

        Assert.Contains("41 FPS", text);
        Assert.Contains("worst frame 200 ms (150 ms of it Tyrant's)", text);
        Assert.Contains("1 frame over 100 ms", text);
    }

    [Fact]
    public void Tyrants_own_time_is_an_average_per_frame_with_the_costly_parts_first()
    {
        var report = new PerformanceReport();
        for (var i = 0; i < 10; i++) report.AddFrame(0.02, Own(update: 0.1, rigs: 0.5));

        var line = Assert.Single(report.Lines(Numbers()), l => l.Contains("Tyrant's own code"));

        Assert.Contains("0.60 ms of each 20.0 ms frame", line);
        Assert.Contains("rig edits 0.50, regular checks 0.10", line);
        Assert.DoesNotContain("looks", line); // a part that took nothing is left out
    }

    [Fact]
    public void Every_part_has_its_own_name()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Enumerable.Repeat(1.0, CostMeter.Parts).ToArray());

        var line = Assert.Single(report.Lines(Numbers()), l => l.Contains("Tyrant's own code"));

        Assert.Equal(CostMeter.Parts, line.Split(" 1.00").Length - 1);
        Assert.Contains("sounds 1.00", line);
    }

    [Fact]
    public void Graphics_memory_says_how_much_is_mod_textures()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own());

        var line = Assert.Single(report.Lines(Numbers()), l => l.Contains("Graphics memory"));

        Assert.Contains("the game uses 6144 MB of the 7168 MB Windows allows it", line);
        Assert.Contains("card: 8192 MB", line);
        Assert.Contains("mod textures 2048 MB (61)", line);
        Assert.DoesNotContain("TOO MUCH", line);
    }

    [Fact]
    public void More_graphics_memory_than_allowed_is_pointed_out()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own());
        var numbers = Numbers();
        numbers.GameBytes = 7500L << 20;

        Assert.Contains(report.Lines(numbers), l => l.Contains("TOO MUCH"));
    }

    [Fact]
    public void Numbers_that_could_not_be_read_are_said_to_be_unknown()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own());
        var numbers = Numbers();
        numbers.GameBytes = numbers.AllowedBytes = null;
        numbers.Animals = null;

        var text = string.Join("\n", report.Lines(numbers));

        Assert.Contains("the game's use is unknown", text);
        Assert.Contains("mod textures 2048 MB (61)", text);
        Assert.Contains("Animals: unknown", text);
    }

    [Fact]
    public void The_processor_and_the_graphics_card_are_averaged_apart()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own(), new FrameTimes(10, 4, 18));
        report.AddFrame(0.02, Own(), new FrameTimes(14, 6, 22));
        var numbers = Numbers();
        (numbers.DrawCalls, numbers.Triangles) = (4210, 8_123_456);

        var line = Assert.Single(report.Lines(numbers), l => l.Contains("graphics card"));

        Assert.Contains("main thread 12.0 ms (and 8.0 ms waiting), render thread 5.0 ms, graphics card at most 20.0 ms (waiting can be in it)", line);
        Assert.Contains("4210 draw calls, 8.1 million triangles", line);
    }

    [Fact]
    public void Frames_without_times_do_not_pull_the_average_down()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own(), new FrameTimes(10, 4, 18));
        report.AddFrame(0.02, Own(), new FrameTimes(0, 0, 0)); // the graphics driver had no answer yet

        Assert.Contains(report.Lines(Numbers()), l => l.Contains("main thread 10.0 ms (and 10.0 ms waiting), render thread 4.0 ms, graphics card at most 18.0 ms"));
    }

    [Fact]
    public void Times_nobody_gave_are_unknown()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own());

        Assert.Contains(report.Lines(Numbers()), l => l.Contains("main thread unknown, render thread unknown, graphics card unknown"));
    }

    [Fact]
    public void A_main_thread_that_never_waits_has_no_negative_waiting_time()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own(), new FrameTimes(20.4, 4, 18)); // measured by another clock

        Assert.Contains(report.Lines(Numbers()), l => l.Contains("main thread 20.4 ms (and 0.0 ms waiting)"));
    }

    [Theory]
    [InlineData(1, 60.0, -1, "vertical sync at 60 a second")]
    [InlineData(2, 59.94, 144, "vertical sync at 30 a second")] // every second picture; Unity then ignores the other limit
    [InlineData(1, 0.0, -1, "vertical sync")] // the screen's rate is not known
    [InlineData(0, 60.0, 90, "90 a second")]
    [InlineData(0, 60.0, -1, "none")]
    [InlineData(0, 60.0, 0, "none")]
    public void What_holds_the_frame_rate_back_on_purpose_is_named(int verticalSync, double screenHz, int limit, string says)
    {
        // Waiting for the screen looks like a slow graphics card otherwise.
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own(), new FrameTimes(10, 4, 18));
        var numbers = Numbers();
        (numbers.VerticalSync, numbers.ScreenHz, numbers.FrameLimit) = (verticalSync, screenHz, limit);

        Assert.Contains(report.Lines(numbers), l => l.StartsWith("  Per frame:") && l.EndsWith("; frame limit: " + says + "."));
    }

    [Fact]
    public void An_unknown_frame_limit_is_not_mentioned()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own());

        Assert.DoesNotContain(report.Lines(Numbers()), l => l.Contains("frame limit"));
    }

    [Fact]
    public void All_textures_are_named_beside_the_mods()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own());
        var numbers = Numbers();
        numbers.AllTextureBytes = 5000L << 20;

        Assert.Contains(report.Lines(numbers), l => l.Contains("all textures 5000 MB, mod textures 2048 MB (61)"));
    }

    [Fact]
    public void A_graphics_card_windows_does_not_know_has_no_numbers()
    {
        Assert.Null(VideoMemory.Read(-1, -1));
    }

    [Fact]
    public void Animals_from_mods_are_counted_apart()
    {
        var report = new PerformanceReport();
        report.AddFrame(0.02, Own());

        Assert.Contains(report.Lines(Numbers()), l => l.Contains("Animals: 84, of which 12 of mod species (3 species) and 9 with a mod skin"));
    }

    [Fact]
    public void Numbers_look_the_same_in_every_language()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            var report = new PerformanceReport();
            report.AddFrame(0.02, Own(rigs: 0.5));
            Assert.Contains(report.Lines(Numbers()), l => l.Contains("0.50 ms of each 20.0 ms frame"));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }
}
