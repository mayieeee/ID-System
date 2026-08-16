using System.IO;
using OpenCvSharp;

namespace SchoolIdManagementSystem.Services;

public sealed class WebcamCaptureService : IDisposable
{
    private VideoCapture? _capture;
    private Mat? _latestFrame;

    public static Task<IReadOnlyList<int>> DetectDeviceIndexesAsync(CancellationToken cancellationToken, int maxDevices = 6)
    {
        return Task.Run<IReadOnlyList<int>>(() => DetectDeviceIndexes(maxDevices, cancellationToken));
    }

    public static List<int> DetectDeviceIndexes(int maxDevices = 6, CancellationToken cancellationToken = default)
    {
        var devices = new List<int>();

        for (var index = 0; index < maxDevices; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var capture = new VideoCapture(index);
                if (capture.IsOpened())
                {
                    devices.Add(index);
                }
            }
            catch
            {
                // Missing, unavailable, or busy devices are expected during probing.
            }
        }

        return devices;
    }

    public bool IsRunning => _capture?.IsOpened() == true;

    public void Initialize(int deviceIndex)
    {
        Stop();

        _capture = new VideoCapture(deviceIndex);
        if (!_capture.IsOpened())
        {
            _capture.Dispose();
            _capture = null;
            throw new InvalidOperationException("Could not open the selected webcam.");
        }

        _capture.Set(VideoCaptureProperties.FrameWidth, 1280);
        _capture.Set(VideoCaptureProperties.FrameHeight, 720);
    }

    public Mat? ReadFrame()
    {
        if (_capture is null || !_capture.IsOpened())
        {
            return null;
        }

        var frame = new Mat();
        if (!_capture.Read(frame) || frame.Empty())
        {
            frame.Dispose();
            return null;
        }

        _latestFrame?.Dispose();
        _latestFrame = frame.Clone();
        return frame;
    }

    public string SaveLatestFrame(string lrn)
    {
        if (_latestFrame is null || _latestFrame.Empty())
        {
            throw new InvalidOperationException("No camera frame is available to save.");
        }

        AppStorageService.EnsureStorageFolders();
        var outputPath = Path.Combine(AppStorageService.PhotoOriginalDirectory, $"{SanitizeFileName(lrn)}_webcam.jpg");
        Cv2.ImWrite(outputPath, _latestFrame, [new ImageEncodingParam(ImwriteFlags.JpegQuality, 95)]);
        return outputPath;
    }

    public void Stop()
    {
        _latestFrame?.Dispose();
        _latestFrame = null;
        _capture?.Release();
        _capture?.Dispose();
        _capture = null;
    }

    public void Dispose()
    {
        Stop();
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value;
    }
}
