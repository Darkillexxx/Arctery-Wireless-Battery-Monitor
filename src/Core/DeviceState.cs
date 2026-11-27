using System;

namespace Arctery
{
    // ------------------------------------------------------------------ model

    public enum DevKind { Other, Mouse, Keyboard, Headset, Gamepad, Speaker }

    class DeviceState
    {
        public string Key;
        public string Name;
        public string Source;
        public DevKind Kind;
        public int Percent = -1;
        public bool Charging;
        public bool Connected = true;
        public DateTime Updated;

        public DeviceState Clone() { return (DeviceState)MemberwiseClone(); }
    }
}
