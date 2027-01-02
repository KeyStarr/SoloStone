using System;
using System.Runtime.InteropServices;

// Reads the pad through XInput: on Windows from the system, under Proton from Wine, which shows Steam Input's pad as an Xbox one.
// The client's own Unity input has no gamepad axes set up, so its sticks cannot be read there. No pad, no library or a Mac: no input.
internal static class PadDevice
{
#if !SOLOSTONE_MACOS
    [StructLayout(LayoutKind.Sequential)]
    private struct Gamepad { internal ushort Buttons; internal byte LeftTrigger, RightTrigger; internal short LeftX, LeftY, RightX, RightY; }
    [StructLayout(LayoutKind.Sequential)]
    private struct State { internal uint Packet; internal Gamepad Pad; }
    [DllImport("xinput1_4", EntryPoint = "XInputGetState")] private static extern uint GetState14(uint index, out State state);
    [DllImport("xinput9_1_0", EntryPoint = "XInputGetState")] private static extern uint GetState91(uint index, out State state);

    private const int Slots = 4;
    // Asking about an empty slot is slow on Windows, so empty slots are only looked at now and then.
    private const float Rescan = 3f;
    private static readonly bool[] present = new bool[Slots];
    private static float nextScan;
    private static int library = 14;

    internal static bool Read(float now, out PadState pad)
    {
        pad = default(PadState);
        if (library == 0) return false;
        bool scan = now >= nextScan, any = false;
        if (scan) nextScan = now + Rescan;
        for (uint slot = 0; slot < Slots; slot++)
        {
            if (!present[slot] && !scan) continue;
            if (!(present[slot] = Get(slot, out State state))) continue;
            var read = new PadState {
                Buttons = (PadButtons)state.Pad.Buttons, LeftX = Axis(state.Pad.LeftX), LeftY = Axis(state.Pad.LeftY),
                RightX = Axis(state.Pad.RightX), RightY = Axis(state.Pad.RightY)
            };
            // Two pads: the one in use.
            if (!any || (!pad.Any && read.Any)) pad = read;
            any = true;
        }
        return any;
    }

    private static bool Get(uint slot, out State state)
    {
        state = default(State);
        while (library != 0)
        {
            try { return (library == 14 ? GetState14(slot, out state) : GetState91(slot, out state)) == 0; }
            catch (Exception error) when (error is DllNotFoundException || error is EntryPointNotFoundException) { library = library == 14 ? 91 : 0; }
        }
        return false;
    }

    private static float Axis(short value) => Math.Max(-1f, value / 32767f);
#else
    internal static bool Read(float now, out PadState pad) { pad = default(PadState); return false; }
#endif
}
