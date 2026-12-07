using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Kiln;

namespace AutoDoorsKiln;

// Timing Log (1.3.2, from the 1.3.2-dev timing build: Kiln's stats showed Auto Doors at 11-14 ms/s with 15-21 ms single-step
// spikes). Each part of the tick is timed; with the Timing Log setting on, every ProfEverySteps one kiln.log line gives, per
// part: total ms, calls, max ms. Off, the counts are dropped at once so nothing piles up.
public sealed partial class AutoDoorsMod
{
    private const ulong ProfEverySteps = 1800;   // 30 s at 60 steps a second
    private sealed class ProfPart { public double Total, Max; public int Calls; }
    private readonly Dictionary<string, ProfPart> _prof = new();
    private ulong _profSince, _profSteps;
    private int _profTriggers;
    private int _profCulled;

    private void Timed(string part, long start)
    {
        double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        if (!_prof.TryGetValue(part, out var p)) _prof[part] = p = new ProfPart();
        p.Total += ms;
        p.Calls++;
        if (ms > p.Max) p.Max = ms;
    }

    private void ProfStep()
    {
        if (!S.TimingLog)
        {
            _prof.Clear();
            _profCulled = 0;
            _profSteps = 0;
            _profSince = 0;
            return;
        }
        _profSteps++;
        if (_profSince == 0) _profSince = _step;
        if (_step - _profSince < ProfEverySteps) return;
        var sb = new StringBuilder();
        sb.Append($"auto doors timing ({_profSteps} steps, {(_step - _profSince) / 60.0:0} s):");
        foreach (var (name, p) in _prof.OrderByDescending(kv => kv.Value.Total))
            sb.Append($" {name} {p.Total:0.0} ms/{p.Calls} max {p.Max:0.00};");
        int secret = _doors.Values.Count(d => d.Secret), inBase = _doors.Values.Count(d => d.InBase);
        sb.Append($" doors {_doors.Count} (in base {inBase}, secret {secret}), triggers {_profTriggers}, creatures {_creatures.Count}, culled {_profCulled}");
        Log.Info(sb.ToString());
        _prof.Clear();
        _profSince = _step;
        _profSteps = 0;
        _profCulled = 0;
    }
}
