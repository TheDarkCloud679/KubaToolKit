namespace KubaToolKit.Modules.S3Explorer.Models;

// Reported once per chunk while DownloadAsZip streams an S3 object
// straight into a zip entry -- download and compression happen in the
// same pass. OverallPercent is across every file in the batch (by bytes),
// not just the one currently streaming, so the bar moves smoothly across
// the whole download instead of resetting to 0 at each file.
public class ZipDownloadProgress
{
    public int FileIndex { get; set; }

    public int FileCount { get; set; }

    public string FileName { get; set; } = "";

    public int OverallPercent { get; set; }
}
