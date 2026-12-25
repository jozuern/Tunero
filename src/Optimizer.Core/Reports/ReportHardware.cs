using System.Globalization;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Reports;

public static partial class ReportBuilder
{
    internal sealed partial class Work
    {
        // ---------------- Hardware ----------------

        /// <summary>The PC in ten lines at most, from the named fields only; what was not read has no line.</summary>
        public IReadOnlyList<ReportLine> Hardware()
        {
            var p = _input.Profile;
            var lines = new List<ReportLine>();
            void Line(string key, params string?[] parts)
            {
                var text = string.Join(", ", parts.Where(s => !string.IsNullOrWhiteSpace(s)));
                if (text.Length > 0) lines.Add(new ReportLine(T("hw." + key), text));
            }
            Line("windows", $"Windows 11 {Edition(p.Os.Edition)} {Gate.Text(p.Os.DisplayVersion)}".TrimEnd(), p.Os.BuildString);
            // A desktop's maker and model are often empty words of the board ("System Product Name"); the board has a line of its own.
            if (p.System is { } system)
                Line("pc", Labels.Current.Get(_lang, p.IsLaptop ? "hw.laptop" : "hw.desktop"),
                    p.IsLaptop ? Gate.Text($"{system.Manufacturer} {(system.Family.Trim().Length > 0 ? system.Family : system.Model)}") : null);
            if (p.Cpu is { } cpu) Line("cpu", Gate.Text(cpu.ShortName), string.Format(CultureInfo.InvariantCulture, Labels.Current.Get(_lang, "hw.coresThreadsValue"), cpu.Cores, cpu.Threads));
            foreach (var g in Cards(p).Take(2))
                Line("gpu", Gate.Text(g.ShortName), g.VramBytes is > 0 and var vram ? ByteSize.Format(vram) : null,
                    (g.NvidiaDriverVersion ?? g.DriverVersion) is { Length: > 0 } driver ? string.Format(CultureInfo.InvariantCulture, Labels.Current.Get(_lang, "hw.driverValue"), Gate.Text(driver, version: true)) : null);
            Line("memory", Memory(p.Memory), p.Memory is { Modules.Count: > 0 } m ? T("hw.modulesValue", m.Modules.Count) : null);
            if (p.Displays is { Count: > 0 } displays) Line("display", [.. displays.OrderByDescending(d => d.IsPrimary).Take(3).Select(d => $"{Gate.Text(d.FriendlyName)} ({Mode(d)})")]);
            if (p.Storage is { } storage) Line("drives", [.. storage.Disks.Take(4).Select(Disk), .. storage.Volumes.Where(v => v.IsSystem).Take(1).Select(v => T("hw.freeValue", Letter(v.Root), ByteSize.Format(v.FreeBytes), ByteSize.Format(v.SizeBytes)))]);
            if (p.Firmware is { } fw)
            {
                Line("board", Gate.Text(fw.Board), fw.BiosVersion.Trim().Length == 0 ? null
                    : $"BIOS {Gate.Text(fw.BiosVersion, version: true)}{(fw.BiosDate is { } date ? $" ({Day(date)})" : "")}");
                Line("security", T("hw.secureBoot", State(fw.SecureBoot)), T("hw.tpm", State(fw.TpmPresent)), T("hw.hvci", Value(fw.HvciRunning ? "on" : "off")));
            }
            if (Connected(p) is { } network) Line("network", network);
            return lines;
        }

        private static IEnumerable<GpuInfo> Cards(HardwareProfile p) =>
            (p.Gpus ?? []).Where(g => g.Kind != GpuKind.Virtual).OrderBy(g => g.Kind switch { GpuKind.Discrete => 0, GpuKind.Integrated => 1, _ => 2 });

        private string State(TriState state) => Value(state switch { TriState.Yes => "on", TriState.No => "off", _ => "unknown" });

        /// <summary>Windows' own name of the edition; one that is not known here is not shown.</summary>
        private static string Edition(string id) => id switch
        {
            "Professional" => "Pro", "Core" or "CoreSingleLanguage" or "CoreCountrySpecific" => "Home", "Enterprise" => "Enterprise", "Education" => "Education",
            "ProfessionalWorkstation" => "Pro for Workstations", "ProfessionalEducation" => "Pro Education", "EnterpriseS" => "Enterprise LTSC", "ServerRdsh" => "Enterprise multi-session", _ => "",
        };

        private static string? Memory(MemoryInfo? memory)
        {
            if (memory is null) return null;
            var first = memory.Modules.FirstOrDefault();
            var type = first is null || first.Type == "Unknown" ? "" : " " + first.Type;
            return ByteSize.Format(memory.TotalBytes) + type + (memory.Modules.Select(RamSpeed.NormalizeConfigured).FirstOrDefault(s => s is > 0) is { } speed ? $", {speed} MT/s" : "");
        }

        private string Mode(DisplayInfo d) => T("hw.modeValue", d.Width, d.Height, Math.Round(d.CurrentRefresh.Hz));

        private string Disk(PhysicalDisk d)
        {
            var labels = Labels.Current;
            var kind = $"{(d.BusType is DiskBus.Other ? "" : labels.Get(_lang, $"value.bus{d.BusType}"))} {(d.MediaType is DiskMedia.Hdd or DiskMedia.Ssd ? labels.Get(_lang, $"value.media{d.MediaType}") : "")}".Trim();
            // Only the maker's own name: the one Windows shows can be changed.
            var name = Gate.Text(d.Model);
            return $"{(name.Length > 0 ? name : labels.Get(_lang, "fact.disk"))} ({string.Join(", ", new[] { d.SizeBytes > 0 ? ByteSize.Format(d.SizeBytes) : "", kind }.Where(s => s.Length > 0))})";
        }

        private static string Letter(string root) => root.Length >= 2 && char.IsAsciiLetter(root[0]) && root[1] == ':' ? $"{char.ToUpperInvariant(root[0])}:" : "";

        /// <summary>How the PC is connected and how fast, without the name of the adapter or the network.</summary>
        private string? Connected(HardwareProfile p)
        {
            var up = (p.Extras?.Nics ?? []).Where(n => n.IsUp && n.IsPhysical && n.SpeedBps > 0).OrderByDescending(n => n.SpeedBps).FirstOrDefault();
            if (up is null) return null;
            var mbps = up.SpeedBps / 1_000_000d;
            return $"{T(up.Type == "Wi-Fi" ? "hw.wifi" : "hw.ethernet")}, {(mbps >= 1000 ? $"{mbps / 1000:0.##} Gbit/s" : $"{mbps:0} Mbit/s")}";
        }

        // ---------------- Benchmark ----------------

        /// <summary>The two sets compared last, or the newest set when there are not two.</summary>
        public (RunSet? A, RunSet? B) Sets()
        {
            if (_input.Benchmark is not { Sets.Count: > 0 } saved) return (null, null);
            return saved.Set(saved.Before) is { } a && saved.Set(saved.After) is { } b && a.Id != b.Id ? (a, b) : (saved.Set(saved.After) ?? saved.Set(saved.Before) ?? saved.Sets[^1], null);
        }

        /// <summary>The game's name when names are allowed, else words for "not shown"; the names of the sets are the user's own and never shown.</summary>
        public string Game => _input.Benchmark is not { } saved ? "" : Gate.Program(saved.Title ?? Path.GetFileNameWithoutExtension(saved.Game)) is { Length: > 0 } name ? name : T("bench.gameHidden");

        /// <summary>"A 5 (2026-09-30), B 5 (2026-10-01)": the days say which side came first.</summary>
        private string RunCounts(RunSet a, RunSet b)
        {
            static string Last(RunSet set) => Day(set.Runs.Max(r => r.Captured).ToLocalTime());
            return T("bench.runsValue", a.Runs.Count, Last(a), b.Runs.Count, Last(b));
        }

        private static string Fps(double value) => value.ToString("0.0", CultureInfo.CurrentCulture);

        private ReportBenchmark Benchmark()
        {
            var (a, b) = Sets();
            if (a is null) return new ReportBenchmark(T("bench"), [], T("bench.none"));
            var lines = new List<ReportLine> { new(T("bench.game"), Game) };
            if (b is null)
            {
                lines.Add(new(T("bench.runs"), $"{a.Runs.Count} ({Day(a.Runs.Max(r => r.Captured).ToLocalTime())})"));
                lines.Add(new(T("bench.average"), Fps(a.Stats.Average(r => r.AverageFps))));
                lines.Add(new(T("bench.low"), Fps(a.Stats.Average(r => r.OnePercentLowFps))));
                return new ReportBenchmark(T("bench"), lines, T("bench.single"));
            }
            lines.Add(new(T("bench.runs"), RunCounts(a, b)));
            lines.Add(new(T("bench.average"), T("bench.pair", Fps(a.Stats.Average(r => r.AverageFps)), Fps(b.Stats.Average(r => r.AverageFps)))));
            lines.Add(new(T("bench.low"), T("bench.pair", Fps(a.Stats.Average(r => r.OnePercentLowFps)), Fps(b.Stats.Average(r => r.OnePercentLowFps)))));
            var differs = MeasureContext.Differences(a.Context, b.Context);
            if (differs.Count > 0) lines.Add(new(T("bench.differs"), string.Join(", ", differs.Select(Difference))));
            return new ReportBenchmark(T("bench"), lines, BenchmarkResult(a, b));
        }

        /// <summary>What the runs say about the average frame rate, in the words of the Performance page.</summary>
        public string BenchmarkResult(RunSet a, RunSet b)
        {
            var c = RunComparer.Compare(a.Stats, b.Stats, r => r.AverageFps);
            string Sure(string key, double near, double far) => T(key, Fps(Math.Abs(c.ChangePercent)), Fps(near), Fps(far));
            return c.Result switch
            {
                Comparison.NotEnoughRuns => T("bench.fewRuns", RunComparer.MinRuns),
                Comparison.NoSpread => T("bench.noSpread"),
                Comparison.NoMeasurableDifference => (HeldAt(a) ?? HeldAt(b)) is { } held ? T("bench.capped", Fps(held))
                    : c.Detectable == 0 ? T("bench.same") : T("bench.noDifference", Fps(c.DetectablePercent)),
                Comparison.TooSmall => T(c.Difference > 0 ? "bench.betterSmall" : "bench.worseSmall", Fps(Math.Abs(c.ChangePercent))),
                Comparison.Better => Sure("bench.better", c.LowPercent, c.HighPercent),
                _ => Sure("bench.worse", -c.HighPercent, -c.LowPercent),
            };
        }

        /// <summary>The frame rate most runs of a set were held at; null for none.</summary>
        private static double? HeldAt(RunSet set)
        {
            var runs = set.Stats.ToList();
            var held = runs.Where(r => FrameLimit.IsCap(r.Limit)).ToList();
            return held.Count * 2 > runs.Count ? held.Average(r => r.LimitFps ?? r.AverageFps) : null;
        }

        private string Difference(ContextDifference d)
        {
            var name = T($"bench.diff.{d.Part}");
            string Pair(Func<MeasureContext, string?> value) => T("bench.diffValue", name, Gate.Text(value(d.Before)), Gate.Text(value(d.After)));
            return d.Part switch
            {
                ContextPart.GraphicsCard => Pair(c => c.GraphicsCard),
                ContextPart.GraphicsDriver => T("bench.diffValue", name, Gate.Text(d.Before.GraphicsDriver, version: true), Gate.Text(d.After.GraphicsDriver, version: true)),
                ContextPart.Windows => Pair(c => c.Windows),
                ContextPart.Display => Pair(c => T("hw.modeValue", c.Width, c.Height, c.RefreshHz)),
                ContextPart.Memory => Pair(c => $"{c.MemoryMts} MT/s"),
                ContextPart.Changes => Pair(c => c.Changes.Count.ToString(CultureInfo.CurrentCulture)),
                // The name of a power plan is the user's; when the game was updated says enough.
                _ => name,
            };
        }
    }
}
