using System;
using System.Collections.Generic;
using System.Diagnostics;
using Tyrant.Framework.Core;
using Unity.Profiling;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// The opt-in performance report (<see cref="PerformanceSwitch"/>): once a minute in a park it writes to the log how fast the
    /// game runs, what Tyrant's own code takes, and how full the graphics memory is. Off, the hooks only ask one bool.
    /// </summary>
    internal static class PerformanceModule
    {
        /// <summary>Left out after a park loaded and after the game's window was away: the game catches up then.</summary>
        private const double SettleSeconds = 10, FocusSeconds = 1;

        private static readonly CostMeter Meter = new CostMeter(Stopwatch.GetTimestamp, Stopwatch.Frequency);
        private static readonly PerformanceReport Report = new PerformanceReport();
        private static ProfilerRecorder _main, _render, _card, _drawCalls, _triangles;
        private static double _wait = SettleSeconds;
        private static int _failures;

        public static void Start()
        {
            if (!PerformanceSwitch.IsOn(FrameworkMod.TyrantDirectory)) return;
            try
            {
                // Counters a released game has too (checked in Unity 6000.3.27f2); one that is missing reads as unknown.
                _main = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Main Thread Frame Time");
                _render = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Render Thread Frame Time");
                _card = ProfilerRecorder.StartNew(ProfilerCategory.Render, "GPU Frame Time");
                _drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                _triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            }
            catch (Exception ex)
            {
                Failed(ex); // the rest of the report does not need them
            }
            Meter.On = true;
            FrameworkMod.Log.Msg($"Performance report is on: {PerformanceReport.Interval:0} seconds in a park give one report here. Graphics card: {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}.");
        }

        public static bool IsOn => Meter.On;

        /// <summary>Always followed by <see cref="Leave"/> in a finally block.</summary>
        public static void Enter(CostPart part) => Meter.Enter(part);

        public static void Leave() => Meter.Leave();

        /// <summary>First thing every frame: the frame that just ended, with what Tyrant did in it.</summary>
        public static void Tick()
        {
            if (!Meter.On) return;
            try
            {
                var own = Meter.TakeFrame();
                var seconds = Time.unscaledDeltaTime;
                if (!LookEditorModule.ParkIsLoaded)
                {
                    Restart(); // menus and loading screens say nothing about a park
                    _wait = SettleSeconds;
                    return;
                }
                if (!Application.isFocused) _wait = Math.Max(_wait, FocusSeconds);
                else if (_wait > 0) _wait -= seconds;
                else
                {
                    Report.AddFrame(seconds, own, new FrameTimes(Ms(_main), Ms(_render), Ms(_card)));
                    if (!Report.Due) return;
                    foreach (var line in Report.Lines(Read())) FrameworkMod.Log.Msg(line);
                    Restart();
                    _wait = double.Epsilon; // the frame that wrote this is left out
                }
            }
            catch (Exception ex)
            {
                Restart();
                Failed(ex);
            }
        }

        private static void Restart()
        {
            Report.Restart();
            RigModule.RestartCosts();
        }

        private static double Ms(ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue / 1e6 : 0;

        private static long? Count(ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue : (long?)null;

        private static PerformanceNumbers Read()
        {
            var memory = VideoMemory.Read(SystemInfo.graphicsDeviceVendorID, SystemInfo.graphicsDeviceID);
            var numbers = new PerformanceNumbers
            {
                CardMb = SystemInfo.graphicsMemorySize,
                GameBytes = memory?.Used,
                AllowedBytes = memory?.Allowed,
                AllTextureBytes = (long)Texture.currentTextureMemory,
                ModTextureBytes = TextureCache.LoadedBytes,
                ModTextures = TextureCache.LoadedCount,
                DrawCalls = Count(_drawCalls),
                Triangles = Count(_triangles),
                Rigs = RigModule.Costs(),
                VerticalSync = QualitySettings.vSyncCount,
                ScreenHz = Screen.currentResolution.refreshRateRatio.value,
                FrameLimit = Application.targetFrameRate,
            };
            if (MaterialsModule.LoadedAnimalContexts(out var animals) is { } total)
            {
                numbers.Animals = total;
                var species = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var animal in animals)
                {
                    if (animal.CustomSpeciesModId != null)
                    {
                        numbers.ModSpeciesAnimals++;
                        species.Add(animal.Species);
                    }
                    if (animal.ModSkin != null) numbers.ModSkinAnimals++;
                }
                numbers.ModSpecies = species.Count;
            }
            return numbers;
        }

        private static void Failed(Exception ex)
        {
            if (_failures++ < 3) FrameworkMod.Log.Warning("The performance report could not be made this time: " + ex.GetBaseException().Message);
        }
    }
}
