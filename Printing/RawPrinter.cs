using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PAL_Labels_Printer.Printing;

/// <summary>
/// Sends ZPL to a Windows printer as one raw spooler job: the driver passes the bytes to the printer unchanged.
/// Both methods block; call them off the UI thread.
/// </summary>
internal static class RawPrinter
{
    private const int PrinterAttributeWorkOffline = 0x400;
    private const int PrinterStatusPaused = 0x1, PrinterStatusError = 0x2, PrinterStatusOffline = 0x80,
        PrinterStatusNotAvailable = 0x1000;

    /// <summary>
    /// Writes <paramref name="data"/> to <paramref name="printer"/> as one job named <paramref name="document"/>.
    /// Throws <see cref="Win32Exception"/> with the Windows error code (e.g. 1801: no such printer; 1722: spooler not running).
    /// </summary>
    public static void Send(string printer, string document, byte[] data)
    {
        if (!OpenPrinter(printer, out var handle, IntPtr.Zero))
            throw new Win32Exception();
        try
        {
            if (StartDocPrinter(handle, 1, new DocInfo { DocName = document }) == 0)
                throw new Win32Exception();
            try
            {
                if (!StartPagePrinter(handle))
                    throw new Win32Exception();
                for (int sent = 0; sent < data.Length;)
                {
                    if (!WritePrinter(handle, data[sent..], data.Length - sent, out int written) || written == 0)
                        throw new Win32Exception();
                    sent += written;
                }
                if (!EndPagePrinter(handle) || !EndDocPrinter(handle))
                    throw new Win32Exception();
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

    /// <summary>
    /// True when Windows reports <paramref name="printer"/> offline, paused, in error or not available.
    /// False when the state cannot be read, so an unknown state never blocks printing.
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
                int status = Marshal.ReadInt32(buffer, 13 * IntPtr.Size + 5 * sizeof(int));
                return (attributes & PrinterAttributeWorkOffline) != 0
                       || (status & (PrinterStatusPaused | PrinterStatusError | PrinterStatusOffline | PrinterStatusNotAvailable)) != 0;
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
