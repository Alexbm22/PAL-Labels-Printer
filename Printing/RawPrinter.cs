using System.ComponentModel;
using System.Runtime.InteropServices;
using PAL_Labels_Printer.Logging;

namespace PAL_Labels_Printer.Printing;

/// <summary>
/// Sends ZPL to a Windows printer as one raw spooler job: the driver passes the bytes to the printer unchanged.
/// Both methods block; call them off the UI thread.
/// </summary>
internal static class RawPrinter
{
    private const int PrinterAttributeWorkOffline = 0x400;
    private const PrinterStatus NotReady =
        PrinterStatus.Paused | PrinterStatus.Error | PrinterStatus.Offline | PrinterStatus.NotAvailable;

    /// <summary>The PRINTER_STATUS_* flags of PRINTER_INFO_2.</summary>
    [Flags]
    private enum PrinterStatus
    {
        Ready = 0, Paused = 0x1, Error = 0x2, PendingDeletion = 0x4, PaperJam = 0x8, PaperOut = 0x10, ManualFeed = 0x20,
        PaperProblem = 0x40, Offline = 0x80, IoActive = 0x100, Busy = 0x200, Printing = 0x400, OutputBinFull = 0x800,
        NotAvailable = 0x1000, Waiting = 0x2000, Processing = 0x4000, Initializing = 0x8000, WarmingUp = 0x10000,
        TonerLow = 0x20000, NoToner = 0x40000, PagePunt = 0x80000, UserIntervention = 0x100000, OutOfMemory = 0x200000,
        DoorOpen = 0x400000, ServerUnknown = 0x800000, PowerSave = 0x1000000,
    }

    /// <summary>
    /// Writes <paramref name="data"/> to <paramref name="printer"/> as one job named <paramref name="document"/>.
    /// Throws <see cref="Win32Exception"/> with the Windows error code (e.g. 1801: no such printer; 1722: spooler not
    /// running) and, at the start of its message, the spooler call that failed.
    /// </summary>
    public static void Send(string printer, string document, byte[] data)
    {
        if (!OpenPrinter(printer, out var handle, IntPtr.Zero))
            throw LastError(nameof(OpenPrinter));
        try
        {
            if (StartDocPrinter(handle, 1, new DocInfo { DocName = document }) == 0)
                throw LastError(nameof(StartDocPrinter));
            try
            {
                if (!StartPagePrinter(handle))
                    throw LastError(nameof(StartPagePrinter));
                for (int sent = 0; sent < data.Length;)
                {
                    if (!WritePrinter(handle, data[sent..], data.Length - sent, out int written) || written == 0)
                        throw LastError(nameof(WritePrinter));
                    sent += written;
                }
                if (!EndPagePrinter(handle))
                    throw LastError(nameof(EndPagePrinter));
                if (!EndDocPrinter(handle))
                    throw LastError(nameof(EndDocPrinter));
            }
            catch (Win32Exception)
            {
                // Deletes the unfinished job, so a half-sent list is not left waiting in the Windows queue.
                AbortPrinter(handle);
                throw;
            }
        }
        finally
        {
            ClosePrinter(handle);
        }
    }

    private static Win32Exception LastError(string call)
    {
        int code = Marshal.GetLastPInvokeError();
        return new Win32Exception(code, $"{call}: {Marshal.GetPInvokeErrorMessage(code)}");
    }

    /// <summary>
    /// True when Windows reports <paramref name="printer"/> offline, paused, in error or not available.
    /// False when the state cannot be read, so an unknown state never blocks printing. The state goes to the log.
    /// </summary>
    public static bool IsOffline(string printer)
    {
        if (!OpenPrinter(printer, out var handle, IntPtr.Zero))
            return false;
        try
        {
            GetPrinter(handle, 2, IntPtr.Zero, 0, out int needed);
            if (needed <= 0)
                return false;
            var buffer = Marshal.AllocHGlobal(needed);
            try
            {
                if (!GetPrinter(handle, 2, buffer, needed, out _))
                    return false;
                // PRINTER_INFO_2: 13 pointers (names, DEVMODE, security descriptor), then the DWORDs Attributes,
                // Priority, DefaultPriority, StartTime, UntilTime, Status.
                int attributes = Marshal.ReadInt32(buffer, 13 * IntPtr.Size);
                var status = (PrinterStatus)Marshal.ReadInt32(buffer, 13 * IntPtr.Size + 5 * sizeof(int));
                bool worksOffline = (attributes & PrinterAttributeWorkOffline) != 0;
                Log.Info($"Printer \"{printer}\": {status}{(worksOffline ? ", works offline (switched off or unplugged)" : "")}");
                return worksOffline || (status & NotReady) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            ClosePrinter(handle);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class DocInfo
    {
        public string DocName = "";
        public string? OutputFile;
        public string DataType = "RAW";
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string name, out IntPtr handle, IntPtr defaults);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr handle);

    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int StartDocPrinter(IntPtr handle, int level, DocInfo info);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr handle, byte[] data, int count, out int written);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool AbortPrinter(IntPtr handle);

    [DllImport("winspool.drv", EntryPoint = "GetPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetPrinter(IntPtr handle, int level, IntPtr buffer, int size, out int needed);
}
