using System;

namespace ThermalInk
{
    public class ConnectionEventArgs : EventArgs
    {
        public bool IsConnected { get; set; }
    }
}
