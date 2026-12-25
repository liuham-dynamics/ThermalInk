using System;

namespace EscPos.NET
{
    public class PrinterErrorEventArgs : EventArgs
    {
        public PrinterErrorEventArgs(string operation, Exception exception)
        {
            Operation = operation;
            Exception = exception;
        }

        public string Operation { get; }

        public Exception Exception { get; }
    }
}
