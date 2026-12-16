namespace JollyBBCEmu.Core
{
    public enum BbcShift
    {
        Physical,
        Released,
        Pressed
    }

    // BBC matrix position and the SHIFT state required to produce a symbol.
    public readonly record struct BbcKeyStroke(int Code, BbcShift Shift = BbcShift.Physical)
    {
        public bool IsValid => Code >= 0 && Code < 128 && (Code & 15) < 10;
    }
}
