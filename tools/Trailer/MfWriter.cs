using System.Runtime.InteropServices;

namespace MODAC2.Trailer;

/// <summary>
/// An H.264 MP4 writer on Windows' own Media Foundation (no download, no other program): frames of 32-bit BGRA pixels go in, top row
/// first, at a fixed frame rate; the MP4 comes out. Used by the trailer maker (0.5.4).
/// </summary>
internal sealed class MfWriter : IDisposable
{
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
        AvgBitrate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), InterlaceMode = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
        FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
        PixelAspect = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
        Video = new("73646976-0000-0010-8000-00aa00389b71"), H264 = new("34363248-0000-0010-8000-00aa00389b71"),
        Rgb32 = new("00000016-0000-0010-8000-00aa00389b71"), HardwareTransforms = new("a634a91c-822b-41b9-a494-4de4643612b0");

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFAttributes
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
        void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
        void SetItem(); void DeleteItem(); void DeleteAllItems();
        void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
        void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long value);
        void SetDouble(); void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid value);
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaType
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
        void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
        void SetItem(); void DeleteItem(); void DeleteAllItems();
        void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
        void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long value);
        void SetDouble(); void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid value);
    }

    [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaBuffer
    {
        void Lock(out IntPtr buffer, out int maxLength, out int currentLength);
        void Unlock();
        void GetCurrentLength(out int length);
        void SetCurrentLength(int length);
        void GetMaxLength(out int length);
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSample
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
        void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
        void SetItem(); void DeleteItem(); void DeleteAllItems(); void SetUINT32(); void SetUINT64(); void SetDouble(); void SetGUID(); void SetString();
        void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
        void GetSampleFlags(); void SetSampleFlags();
        void GetSampleTime(); void SetSampleTime(long time);
        void GetSampleDuration(); void SetSampleDuration(long duration);
        void GetBufferCount(); void GetBufferByIndex(); void ConvertToContiguousBuffer(); void AddBuffer(IMFMediaBuffer buffer);
    }

    [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSinkWriter
    {
        void AddStream(IMFMediaType type, out int index);
        void SetInputMediaType(int index, IMFMediaType type, IMFAttributes? parameters);
        void BeginWriting();
        void WriteSample(int index, IMFSample sample);
        void SendStreamTick(); void PlaceMarker(); void NotifyEndOfSegment(); void Flush();
        void Finalize_();
    }

    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFShutdown();
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateMediaType(out IMFMediaType type);
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateAttributes(out IMFAttributes attributes, int size);
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateSample(out IMFSample sample);
    [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateMemoryBuffer(int length, out IMFMediaBuffer buffer);
    [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IMFAttributes? attributes, out IMFSinkWriter writer);

    private readonly IMFSinkWriter _writer;
    private readonly int _stream, _width, _height;
    private readonly long _frameTicks;
    private long _frames;

    public MfWriter(string path, int width, int height, int fps, int bitrate)
    {
        Check(MFStartup(0x00020070, 0), "MFStartup");
        _width = width; _height = height; _frameTicks = 10_000_000L / fps;
        Check(MFCreateAttributes(out var attributes, 1), "attributes");
        attributes.SetUINT32(HardwareTransforms, 1);
        Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out _writer), "sink writer");
        Check(MFCreateMediaType(out var output), "output type");
        output.SetGUID(MajorType, Video); output.SetGUID(Subtype, H264);
        output.SetUINT32(AvgBitrate, bitrate); output.SetUINT32(InterlaceMode, 2);
        output.SetUINT64(FrameSize, ((long)width << 32) | (uint)height); output.SetUINT64(FrameRate, ((long)fps << 32) | 1u);
        output.SetUINT64(PixelAspect, (1L << 32) | 1u);
        _writer.AddStream(output, out _stream);
        Check(MFCreateMediaType(out var input), "input type");
        input.SetGUID(MajorType, Video); input.SetGUID(Subtype, Rgb32); input.SetUINT32(InterlaceMode, 2);
        input.SetUINT64(FrameSize, ((long)width << 32) | (uint)height); input.SetUINT64(FrameRate, ((long)fps << 32) | 1u);
        input.SetUINT64(PixelAspect, (1L << 32) | 1u); input.SetUINT32(DefaultStride, width * 4);
        _writer.SetInputMediaType(_stream, input, null);
        _writer.BeginWriting();
    }

    private static void Check(int hr, string what) { if (hr < 0) throw new InvalidOperationException($"Media Foundation {what} failed: 0x{hr:X8}"); }

    /// <summary>One frame: width x height BGRA pixels, top row first.</summary>
    public void Write(byte[] bgra)
    {
        var length = _width * _height * 4;
        if (bgra.Length != length) throw new ArgumentException("A frame is width x height x 4 bytes.");
        Check(MFCreateMemoryBuffer(length, out var buffer), "buffer");
        buffer.Lock(out var data, out _, out _);
        Marshal.Copy(bgra, 0, data, length);
        buffer.Unlock(); buffer.SetCurrentLength(length);
        Check(MFCreateSample(out var sample), "sample");
        sample.AddBuffer(buffer);
        sample.SetSampleTime(_frames * _frameTicks); sample.SetSampleDuration(_frameTicks);
        _writer.WriteSample(_stream, sample);
        Marshal.ReleaseComObject(sample); Marshal.ReleaseComObject(buffer);
        _frames++;
    }

    public long Frames => _frames;

    public void Dispose()
    {
        _writer.Finalize_();
        Marshal.ReleaseComObject(_writer);
        MFShutdown();
    }
}
