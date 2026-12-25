using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Text;
using System.Timers;

namespace ThermalInk
{
    /// <summary>
    /// Writes ESC/POS data to an SMB/Samba-shared printer by staging complete jobs in a local
    /// temp file and copying them to the share. Bytes are buffered in memory until Flush is called
    /// (after ~50 ms idle or once >= 200 bytes accumulate).
    /// </summary>
    public class SambaPrinter : BasePrinter
    {
        private readonly object _sync = new object();
        private readonly string _filePath;
        private readonly string _tempFileBasePath;
        private MemoryStream _stream;

        public SambaPrinter(string tempFileBasePath, string filePath)
            : base()
        {
            if (string.IsNullOrWhiteSpace(tempFileBasePath))
            {
                throw new ArgumentException("A temp directory path is required.", nameof(tempFileBasePath));
            }

            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("A destination printer/share path is required.", nameof(filePath));
            }

            _tempFileBasePath = tempFileBasePath;
            Directory.CreateDirectory(_tempFileBasePath);
            _filePath = filePath;
            _stream = new MemoryStream();
            Writer = new BinaryWriter(_stream, new UTF8Encoding(false), leaveOpen: true);
            StartBackgroundLoops();
        }

        protected override void WriteToBinaryWriter(byte[] bytes)
        {
            lock (_sync)
            {
                base.WriteToBinaryWriter(bytes);
            }
        }

        public override void Flush(object sender, ElapsedEventArgs e)
        {
            lock (_sync)
            {
                if (BytesWrittenSinceLastFlush <= 0)
                {
                    return;
                }

                var bytes = Array.Empty<byte>();
                try
                {
                    Writer?.Flush();
                    bytes = _stream.ToArray();
                    _stream.SetLength(0);
                    _stream.Position = 0;
                    BytesWrittenSinceLastFlush = 0;

                    if (bytes.Length == 0)
                    {
                        return;
                    }

                    var tempFilePath = Path.Combine(_tempFileBasePath, $"{Guid.NewGuid():N}.bin");
                    try
                    {
                        File.WriteAllBytes(tempFilePath, bytes);
                        File.Copy(tempFilePath, _filePath, overwrite: true);
                    }
                    finally
                    {
                        try { if (File.Exists(tempFilePath)) { File.Delete(tempFilePath); } } catch { }
                    }
                }
                catch (Exception ex)
                {
                    Logging.Logger?.LogError(ex, "[{Function}]:[{PrinterName}] SambaPrinter flush to '{FilePath}' failed ({ByteCount} bytes).", $"{this}.{System.Reflection.MethodBase.GetCurrentMethod().Name}", PrinterName, _filePath, bytes.Length);
                    FlushError?.Invoke(this, ex);
                }
            }
        }

        /// <summary>Raised when copying a job to the SMB share fails; the job has already been cleared from the buffer.</summary>
        public event EventHandler<Exception> FlushError;

        protected override void OverridableDispose()
        {
            lock (_sync)
            {
                try { _stream?.Dispose(); } catch { }
                _stream = null;
            }
        }
    }
}
