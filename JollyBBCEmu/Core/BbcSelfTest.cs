using JollyBBCEmu.CPU;
using JollyBBCEmu.Disk;
using JollyBBCEmu.Game;
using JollyBBCEmu.Video;

namespace JollyBBCEmu.Core
{
    public static class BbcSelfTest
    {
        public static string Run()
        {
            int passed = 0;
            void Check(bool condition, string test)
            {
                if (!condition)
                {
                    throw new InvalidOperationException("Failed: " + test);
                }

                passed++;
            }

            byte[] os = new byte[0x4000];
            byte[] basic = new byte[0x4000];
            basic[0] = 0x42;
            // LDA #$12; STA $00; LDA #$34; STA $01; JMP $C008.
            byte[] program = [0xA9, 0x12, 0x85, 0x00, 0xA9, 0x34, 0x85, 0x01, 0x4C, 0x08, 0xC0];
            program.CopyTo(os, 0);
            os[0x3FFC] = 0;
            os[0x3FFD] = 0xC0;
            os[0x3FFE] = 0x00;
            os[0x3FFF] = 0xC1;
            os[0x100] = 0x40; // RTI
            os[0x200] = 0x58; // CLI
            os[0x201] = 0x78; // SEI
            os[0x202] = 0xEA; // NOP
            os[0x300] = 0xAD; // LDA &FE4D
            os[0x301] = 0x4D;
            os[0x302] = 0xFE;
            var machine = new BbcMachine(os, basic);
            BbcMemoryBus bus = machine.Bus;
            Check(machine.Cpu.PC == 0xC000, "Reset vector");
            for (int i = 0; i < 4; i++)
            {
                machine.Step();
            }

            Check(bus.Ram[0] == 0x12 && bus.Ram[1] == 0x34, "Native 6502 zero-page RAM, no C64 banking");
            bus.Write(0xFE30, 15);
            Check(bus.Read(0x8000) == 0x42, "BASIC sideways ROM bank");
            bus.Write(0x8000, 0xFF);
            Check(bus.Read(0x8000) == 0x42, "ROM is read-only");
            bus.Write(0xFE30, 3);
            Check(bus.Read(0x8000) == 0xFF && bus.Read(0xFC00) == 0xFF, "Unfitted peripherals and ROM bank");
            bus.Write(0xFEE0, 0x81);
            Check((bus.Read(0xFEE0) & 1) == 0, "Unfitted Tube cannot identify itself as present");
            bus.Write(0xC000, 0);
            Check(bus.Read(0xC000) == 0xA9, "OS is read-only");
            bus.Write(0xFE4E, 0xC0);
            bus.Write(0xFE44, 2);
            bus.Write(0xFE45, 0);
            bus.Tick(16);
            Check(bus.Irq && (bus.Read(0xFE4D) & 0xC0) == 0xC0, "1 MHz VIA timer IRQ");
            machine.Cpu.SetFlag(Flag.I, false);
            machine.Step();
            Check(machine.Cpu.PC == 0xC100, "VIA IRQ vector through reused C64 core");
            bus.Read(0xFE44);
            Check(!bus.Irq, "Timer interrupt acknowledgement");
            machine.Step();
            Check(machine.Cpu.PC == 0xC008, "RTI returns to interrupted address");
            machine.Cpu.PC = 0xC200;
            machine.Cpu.SetFlag(Flag.I, true);
            bus.Write(0xFE44, 2);
            bus.Write(0xFE45, 0);
            bus.Tick(16);
            machine.Step();
            Check(machine.Cpu.PC == 0xC201, "CLI executes with IRQ masked");
            machine.Step();
            Check(machine.Cpu.PC == 0xC202, "NMOS CLI IRQ delay permits following SEI");
            machine.Step();
            Check(machine.Cpu.PC == 0xC100, "Previously sampled IRQ enters after SEI");
            bus.Read(0xFE44);
            machine.Step();
            machine.Cpu.PC = 0xC300;
            Check(machine.Step() is >= 5 and <= 6 && bus.BusWaitCycles > 0, "1 MHz peripheral access stretches 6502 cycles");
            bus.Write(0xFE4E, 0xC0);
            bus.Ram[0x1900] = 0x5A;
            machine.Reset(false);
            Check((bus.SystemVia.InterruptEnable & 0x40) != 0 && bus.Ram[0x1900] == 0x5A, "Warm BREAK preserves system VIA and RAM");
            machine.Reset(true);
            Check((bus.SystemVia.InterruptEnable & 0x7F) == 0 && bus.Ram[0x1900] == 0, "Power cycle resets VIA and RAM");
            bus.Write(0xFE42, 0x0F);
            bus.Write(0xFE40, 3); // IC32 bit 3 low, keyboard manual scan.
            bus.Write(0xFE43, 0x7F);
            bus.Write(0xFE4F, 0x41);
            bus.SetKey(0x41, true);
            Check((bus.Read(0xFE4F) & 0x80) != 0, "BBC key A matrix read");
            bus.SetKey(0x41, false);
            Check((bus.Read(0xFE4F) & 0x80) == 0, "BBC key release");

            // MOS manual column scan: select no column, clear CA2, then select column 1.
            bus.Write(0xFE4C, 4);
            bus.Write(0xFE4F, 15);
            bus.Write(0xFE4D, 1);
            bus.SetKey(0x41, true);
            bus.Write(0xFE4F, 1);
            Check((bus.SystemVia.InterruptFlags & 1) != 0, "CA2 positive edge detects selected keyboard column");
            bus.SetKey(0x41, false);
            bus.Write(0xFE4D, 1);
            bus.Write(0xFE40, 11);
            bus.SetKey(0x41, true);
            bus.Tick(64);
            Check((bus.SystemVia.InterruptFlags & 1) != 0, "Automatic keyboard scan generates CA2");
            bus.SetKey(0x41, false);
            machine.Input.SetKey(machine, 0x32, true);
            machine.Input.SetKey(machine, 0x32, false);
            machine.Input.Advance(machine);
            Check(bus.Keyboard.IsDown(0x32), "Short host tap survives a single worker drain");
            machine.Input.Clear(machine);
            Check(!bus.Keyboard.IsDown(0x32), "Focus loss clears queued matrix keys");
            bus.Write(0xFE4C, 4);
            bus.Write(0xFE4D, 0x10);
            bus.Write(0xFEC0, 0x0E);
            Check((bus.Read(0xFEC0) & 0xC0) == 0x80, "ADC busy after conversion start");
            bus.Tick(20_000);
            Check((bus.Read(0xFEC0) & 0xC0) == 0x40 && (bus.SystemVia.InterruptFlags & 0x10) != 0, "ADC conversion completes and raises CB1");
            Check(bus.Read(0xFEC1) == 0x80, "Neutral ADC value");
            void Crtc(int reg, byte value)
            {
                bus.Write(0xFE00, (byte)reg);
                bus.Write(0xFE01, value);
            }

            Crtc(0, 63);
            Crtc(1, 40);
            Crtc(3, 0x24);
            Crtc(4, 30);
            Crtc(5, 2);
            Crtc(6, 25);
            Crtc(7, 28);
            Crtc(8, 0x93);
            Crtc(9, 18);
            Crtc(12, 0x28);
            Crtc(13, 0);
            Crtc(14, 0x28);
            Crtc(15, 1);
            Crtc(10, 0x52);
            Crtc(11, 19);
            bus.Write(0xFE20, 0x4B);
            bus.Ram[0x7C00] = (byte)'A';
            bus.Ram[0x7C01] = 32;
            Check(bus.ReadVideoAddress(0x2800, 0) == 0x7C00, "Mode 7 video address");
            machine.Display.Render(bus, 0);
            byte[] before = (byte[])machine.Display.Pixels.Clone();
            machine.Display.Render(bus, 8);
            Check(!before.SequenceEqual(machine.Display.Pixels), "6845 cursor blink");
            Check(machine.Display.Pixels.Where((value, index) => index % 4 != 3).Any(value => value != 0), "Mode 7 character rendered");
            Check(Enumerable.Range(0, TeletextFont.CellHeight).All(y => TeletextFont.Row(32, y) == 0), "Blank teletext glyph");
            Check(Enumerable.Range(0, TeletextFont.CellHeight).All(y => TeletextFont.Row(127, y) == ushort.MaxValue), "Solid teletext block");
            Check((TeletextFont.Row('H', 8) & 0x0800) != 0 && (TeletextFont.Row('O', 8) & 0x0800) == 0, "Distinct H crossbar and O counter");
            Check(Enumerable.Range(0, TeletextFont.CellHeight).All(y => (TeletextFont.Row('H', y) & 0x0003) == 0), "Teletext inter-character spacing");
            bus.Write(0xFE21, 0x80);
            Check(bus.Ula.PaletteColor(8) == 7, "Inverted palette writes");

            // A full interlaced frame is 625 scanlines across two 50 Hz fields.
            bus.Crtc.ResetTiming();
            bus.Write(0xFE4C, 4);
            bus.Write(0xFE4D, 2);
            bus.Tick(40_000);
            bus.Tick(40_000);
            Check(bus.Crtc.Fields == 2 && bus.Crtc.VSyncPulses == 2, "CRTC Mode 7 field timing");
            Check((bus.SystemVia.InterruptFlags & 2) != 0, "VSYNC falling edge raises CA1");
            machine.Reset(true);
            Check(machine.RunFrame() && machine.Frames == 1 && machine.TotalCycles >= 40000, "2 MHz / 50 Hz frame execution");
            Fdc8271SelfTest.Run(Check);
            KeyboardMappingSelfTest.Run(Check);
            return $"PASS: {passed} checks (synthetic ROM, no Acorn firmware required).";
        }
    }
}
