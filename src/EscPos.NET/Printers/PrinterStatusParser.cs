using System.Collections.Generic;

namespace EscPos.NET
{
    /// <summary>
    /// Stateful parser for ESC/POS status replies.
    /// Supports 4-byte Automatic Status Back (ASB) blocks (header bits: bit0=0, bit1=0, bit4=1, bit7=0)
    /// and 1-byte real-time DLE EOT replies (printer status pattern (b &amp; 0xF3) == 0x12, e.g. MTP-II 0x16 = online).
    /// Invalid or partial data never raises a status.
    /// </summary>
    internal sealed class PrinterStatusParser
    {
        private readonly List<byte> _buffer = new List<byte>(8);
        private static readonly PrinterStatusEventArgs[] Empty = new PrinterStatusEventArgs[0];

        public IReadOnlyList<PrinterStatusEventArgs> Append(byte value)
        {
            _buffer.Add(value);
            List<PrinterStatusEventArgs> results = null;

            while (_buffer.Count > 0)
            {
                if (IsAsbHeader(_buffer[0]))
                {
                    if (_buffer.Count < 4)
                    {
                        break;
                    }

                    var asb = _buffer.GetRange(0, 4).ToArray();
                    _buffer.RemoveRange(0, 4);
                    if (IsAsbHeader(asb[0]))
                    {
                        (results ??= new List<PrinterStatusEventArgs>()).Add(ParseAsb(asb));
                    }

                    continue;
                }

                var single = _buffer[0];
                _buffer.RemoveAt(0);
                var realTime = ParseRealTimeStatus(single);
                if (realTime != null)
                {
                    (results ??= new List<PrinterStatusEventArgs>()).Add(realTime);
                }
            }

            return results == null ? Empty : results;
        }

        private static bool IsAsbHeader(byte b)
        {
            // Header bits 0, 1 and 7 are 0, and 4 is 1.
            return (b & 0x01) == 0 && (b & 0x02) == 0 && (b & 0x10) != 0 && (b & 0x80) == 0;
        }

        private static PrinterStatusEventArgs ParseAsb(byte[] bytes)
        {
            return new PrinterStatusEventArgs
            {
                // byte[0] header + status flags
                IsCashDrawerOpen = (bytes[0] & 0x04) == 0,
                IsPrinterOnline = (bytes[0] & 0x08) == 0,
                IsCoverOpen = (bytes[0] & 0x20) != 0,
                IsPaperCurrentlyFeeding = (bytes[0] & 0x40) != 0,
                IsWaitingForOnlineRecovery = (bytes[1] & 0x01) != 0,
                IsPaperFeedButtonPushed = (bytes[1] & 0x02) != 0,
                DidRecoverableNonAutocutterErrorOccur = (bytes[1] & 0x04) != 0,
                DidAutocutterErrorOccur = (bytes[1] & 0x08) != 0,
                DidUnrecoverableErrorOccur = (bytes[1] & 0x20) != 0,
                DidRecoverableErrorOccur = (bytes[1] & 0x40) != 0,
                IsPaperLow = (bytes[2] & 0x01) != 0 && (bytes[2] & 0x02) != 0,
                IsPaperOut = (bytes[2] & 0x04) != 0 && (bytes[2] & 0x08) != 0,
            };
        }

        private static PrinterStatusEventArgs ParseRealTimeStatus(byte b)
        {
            // DLE EOT n=1 printer status: fixed bits (mask 0xF3) == 0x12; bit3 0=online; bit2 drawer kick connector status.
            if ((b & 0xF3) == 0x12)
            {
                return new PrinterStatusEventArgs
                {
                    IsPrinterOnline = (b & 0x08) == 0,
                };
            }

            // Other single-byte real-time replies (offline cause, error cause, paper sensor) are
            // acknowledged/consumed but not mapped to the extended ASB status model.
            return null;
        }
    }
}
