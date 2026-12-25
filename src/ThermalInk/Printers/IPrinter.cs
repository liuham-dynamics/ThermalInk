using System;

namespace ThermalInk
{
    public interface IPrinter
    {
        PrinterStatusEventArgs GetStatus();
        void Write(params byte[][] arrays);
        void Write(byte[] bytes);
    }
}