namespace JollyBBCEmu.Core
{
    // Preserve matrix input for games, while allowing PC symbols to select
    // the BBC key and SHIFT state needed by the real MOS keyboard handler.
    public sealed class HostKeyboard
    {
        private const int MinimumHoldFrames = 3;

        private sealed class Press
        {
            public required BbcKeyStroke Stroke { get; init; }
            public long Frame { get; set; }
            public long Sequence { get; init; }
            public bool PendingRelease { get; set; }
        }

        private readonly Dictionary<int, Press> held = new();
        private readonly List<int> releases = new();
        private readonly bool[] applied = new bool[128];
        private long sequence;
        private long bootShiftUntil;

        public void SetKey(BbcMachine machine, int code, bool down)
        {
            SetMappedKey(machine, code, new BbcKeyStroke(code), down);
        }

        public void SetMappedKey(BbcMachine machine, int hostId, BbcKeyStroke stroke, bool down)
        {
            if (down)
            {
                if (!stroke.IsValid)
                {
                    return;
                }

                if (held.TryGetValue(hostId, out Press? existing) && !existing.PendingRelease)
                {
                    return;
                }

                held[hostId] = new Press
                {
                    Stroke = stroke,
                    Frame = machine.Frames,
                    Sequence = ++sequence
                };
                ApplyMatrix(machine);
            }
            else if (held.TryGetValue(hostId, out Press? press))
            {
                press.PendingRelease = true;
                Advance(machine);
            }
        }

        public void Advance(BbcMachine machine)
        {
            bool changed = false;
            if (bootShiftUntil != 0 && (machine.Frames >= bootShiftUntil || machine.Bus.Floppy.BytesRead != 0))
            {
                bootShiftUntil = 0;
                changed = true;
            }

            releases.Clear();
            bool retainModifiers = false;
            foreach ((int id, Press press) in held)
            {
                if (!press.PendingRelease || press.Stroke.Code < 2)
                {
                    continue;
                }

                if (machine.Frames - press.Frame >= MinimumHoldFrames)
                {
                    releases.Add(id);
                }
                else
                {
                    retainModifiers = true;
                }
            }

            if (!retainModifiers)
            {
                foreach ((int id, Press press) in held)
                {
                    if (press.PendingRelease && press.Stroke.Code < 2 && machine.Frames - press.Frame >= MinimumHoldFrames)
                    {
                        releases.Add(id);
                    }
                }
            }

            foreach (int id in releases)
            {
                changed |= held.Remove(id);
            }

            if (changed)
            {
                ApplyMatrix(machine);
            }
        }

        private void ApplyMatrix(BbcMachine machine)
        {
            Span<bool> next = stackalloc bool[128];
            next.Clear();
            Press? latestKey = null;
            foreach (Press press in held.Values)
            {
                next[press.Stroke.Code] = true;
                if (press.Stroke.Code >= 2 && (latestKey == null || latestKey.Sequence < press.Sequence))
                {
                    latestKey = press;
                }
            }

            if (latestKey != null && latestKey.Stroke.Shift != BbcShift.Physical)
            {
                next[0] = latestKey.Stroke.Shift == BbcShift.Pressed;
            }

            if (bootShiftUntil != 0)
            {
                next[0] = true;
            }

            // Remove released ordinary keys before changing SHIFT. Then update
            // modifiers before pressing any new key, avoiding wrong chords.
            for (int code = 2; code < applied.Length; code++)
            {
                if (applied[code] && !next[code])
                {
                    Apply(machine, code, false);
                }
            }

            for (int code = 0; code < 2; code++)
            {
                if (applied[code] != next[code])
                {
                    Apply(machine, code, next[code]);
                }
            }

            for (int code = 2; code < applied.Length; code++)
            {
                if (!applied[code] && next[code])
                {
                    Apply(machine, code, true);
                }
            }
        }

        private void Apply(BbcMachine machine, int code, bool down)
        {
            applied[code] = down;
            machine.Bus.SetKey(code, down);
        }

        public void Clear(BbcMachine machine)
        {
            held.Clear();
            releases.Clear();
            Array.Clear(applied);
            machine.Bus.ClearKeys();
            ApplyMatrix(machine);
        }

        public void BeginBootShift(BbcMachine machine)
        {
            bootShiftUntil = machine.Frames + 100;
            ApplyMatrix(machine);
        }

        public void CancelBootShift(BbcMachine machine)
        {
            bootShiftUntil = 0;
            ApplyMatrix(machine);
        }

        public void OnBreak(BbcMachine machine)
        {
            // Retain held keys across a warm reset, but restart hold timing.
            foreach (Press press in held.Values)
            {
                press.Frame = machine.Frames;
            }

            ApplyMatrix(machine);
        }
    }
}
