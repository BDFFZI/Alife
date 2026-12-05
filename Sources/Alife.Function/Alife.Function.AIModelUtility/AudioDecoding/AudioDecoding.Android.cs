#if ANDROID
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Android.Media;
using Java.Nio;
using Stream = System.IO.Stream;

namespace Alife.Function.AIModelUtility;

public static partial class AudioDecoding
{
    public static partial float[] DecodeFileTo16KMonoFloat(string filePath)
    {
        if (File.Exists(filePath) == false)
            throw new FileNotFoundException("音频文件不存在。", filePath);

        //WAV 可能直接存放 PCM，不需要经过 MediaCodec。
        using (FileStream file = File.OpenRead(filePath))
        using (BinaryReader binary = new(file))
        {
            if (file.Length >= 12 && ReadFourCc(binary) == "RIFF")
            {
                binary.ReadInt32();
                if (ReadFourCc(binary) == "WAVE")
                    return DecodeWave(binary);
            }
        }

        using MediaExtractor extractor = new();
        extractor.SetDataSource(filePath);

        MediaFormat? format = null;
        string? mime = null;
        for (int index = 0; index < extractor.TrackCount; index++)
        {
            MediaFormat candidate = extractor.GetTrackFormat(index);
            string? type = candidate.GetString(MediaFormat.KeyMime);
            if (type?.StartsWith("audio/", StringComparison.Ordinal) == true)
            {
                format = candidate;
                mime = type;
                extractor.SelectTrack(index);
                break;
            }
            candidate.Dispose();
        }

        if (format == null || mime == null)
            throw new NotSupportedException("Android 无法解码此音频格式（SILK 需单独解码器）。");

        using (format)
        using (MediaCodec codec = MediaCodec.CreateDecoderByType(mime)!)
        {
            codec.Configure(format, null, null, MediaCodecConfigFlags.None);
            codec.Start();
            try
            {
                List<float> result = new();
                using MediaCodec.BufferInfo info = new();
                int rate = format.GetInteger(MediaFormat.KeySampleRate);
                int channels = format.GetInteger(MediaFormat.KeyChannelCount);
                int encoding = (int)Encoding.Pcm16bit;
                StreamingResampler resampler = new(rate, channels);
                bool inputDone = false;
                Stopwatch timer = Stopwatch.StartNew();

                while (true)
                {
                    if (timer.Elapsed > TimeSpan.FromMinutes(5))
                        throw new TimeoutException("音频解码超时。");

                    if (inputDone == false)
                    {
                        int index = codec.DequeueInputBuffer(10000);
                        if (index >= 0)
                        {
                            using ByteBuffer input = codec.GetInputBuffer(index)!;
                            input.Clear();
                            int size = extractor.ReadSampleData(input, 0);
                            if (size < 0)
                            {
                                codec.QueueInputBuffer(index, 0, 0, 0, MediaCodecBufferFlags.EndOfStream);
                                inputDone = true;
                            }
                            else
                            {
                                codec.QueueInputBuffer(index, 0, size, extractor.SampleTime, MediaCodecBufferFlags.None);
                                extractor.Advance();
                            }
                        }
                    }

                    int outputIndex = codec.DequeueOutputBuffer(info, 10000);
                    if (outputIndex == (int)MediaCodecInfoState.OutputFormatChanged)
                    {
                        using MediaFormat decoded = codec.OutputFormat!;
                        rate = decoded.GetInteger(MediaFormat.KeySampleRate);
                        channels = decoded.GetInteger(MediaFormat.KeyChannelCount);
                        encoding = (int)Encoding.Pcm16bit;
                        if (OperatingSystem.IsAndroidVersionAtLeast(24) &&
                            decoded.ContainsKey(MediaFormat.KeyPcmEncoding))
                            encoding = decoded.GetInteger(MediaFormat.KeyPcmEncoding);
                        resampler = new StreamingResampler(rate, channels);
                    }
                    else if (outputIndex >= 0)
                    {
                        try
                        {
                            if (info.Size > 0)
                            {
                                using ByteBuffer output = codec.GetOutputBuffer(outputIndex)!;
                                output.Position(info.Offset);
                                output.Limit(info.Offset + info.Size);
                                byte[] bytes = new byte[info.Size];
                                output.Get(bytes);
                                Append(bytes, encoding, rate, resampler, result);
                            }
                        }
                        finally
                        {
                            codec.ReleaseOutputBuffer(outputIndex, false);
                        }

                        if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0)
                            break;
                    }
                }

                return result.ToArray();
            }
            finally
            {
                codec.Stop();
            }
        }
    }

    static float[] DecodeWave(BinaryReader reader)
    {
        int rate = 0;
        int channels = 0;
        int bits = 0;
        int tag = 0;
        byte[]? pcm = null;
        Stream file = reader.BaseStream;

        while (file.Position + 8 <= file.Length)
        {
            string id = ReadFourCc(reader);
            uint length = reader.ReadUInt32();
            long next = file.Position + length + (length % 2);
            if (next > file.Length + 1)
                throw new InvalidDataException("WAV 数据被截断。");

            if (id == "fmt " && length >= 16)
            {
                tag = reader.ReadUInt16();
                channels = reader.ReadUInt16();
                rate = reader.ReadInt32();
                reader.ReadInt32();
                reader.ReadUInt16();
                bits = reader.ReadUInt16();
            }
            else if (id == "data")
            {
                pcm = reader.ReadBytes(checked((int)length));
            }
            file.Position = next;
        }

        int encoding = tag == 1 && bits == 16
            ? (int)Encoding.Pcm16bit
            : tag == 3 && bits == 32
                ? (int)Encoding.PcmFloat
                : 0;
        if (encoding == 0 || pcm == null || rate <= 0 || channels <= 0)
            throw new NotSupportedException("WAV 目前支持 PCM16 或 Float32。");

        List<float> result = new();
        Append(pcm, encoding, rate, new StreamingResampler(rate, channels), result);
        return result.ToArray();
    }

    static string ReadFourCc(BinaryReader reader)
    {
        byte[] bytes = reader.ReadBytes(4);
        return bytes.Length == 4 ? System.Text.Encoding.ASCII.GetString(bytes) : string.Empty;
    }

    static void Append(byte[] bytes, int encoding, int rate, StreamingResampler resampler, List<float> result)
    {
        int width = encoding == (int)Encoding.PcmFloat
            ? 4
            : encoding == (int)Encoding.Pcm16bit
                ? 2
                : throw new NotSupportedException($"不支持的 PCM 编码: {encoding}");
        float[] input = new float[bytes.Length / width];
        for (int index = 0; index < input.Length; index++)
        {
            input[index] = width == 4
                ? BitConverter.ToSingle(bytes, index * 4)
                : BitConverter.ToInt16(bytes, index * 2) / 32768f;
        }

        float[] output = new float[checked((int)Math.Ceiling(input.Length * 16000.0 / rate) + 2)];
        int count = resampler.Process(input, input.Length, output);
        for (int index = 0; index < count; index++)
            result.Add(output[index]);
    }
}
#endif
