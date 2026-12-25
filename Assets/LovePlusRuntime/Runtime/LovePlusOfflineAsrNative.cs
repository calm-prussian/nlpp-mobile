using System;
using System.Runtime.InteropServices;
using System.Text;

namespace LovePlus.Content
{
    /// <summary>
    /// Low-level P/Invoke bindings to the pinned offline whisper.cpp native wrapper (loveplus_asr).
    /// </summary>
    public static class LovePlusOfflineAsrNative
    {
#if UNITY_IOS && !UNITY_EDITOR
        private const string Library = "__Internal";
#else
        private const string Library = "loveplus_asr";
#endif

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int lp_asr_is_available();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr lp_asr_version();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr lp_asr_load_file([MarshalAs(UnmanagedType.LPUTF8Str)] string modelPath);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr lp_asr_load_memory(byte[] data, int length);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int lp_asr_is_multilingual(IntPtr ctx);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern void lp_asr_free(IntPtr ctx);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int lp_asr_transcribe(
            IntPtr ctx,
            float[] pcm16kMono,
            int sampleCount,
            byte[] languageUtf8,
            byte[] initialPromptUtf8,
            int nThreads,
            byte[] outUtf8,
            int outCapacity,
            out float outAvgProb,
            out float outNoSpeechProb);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr lp_asr_last_error();

        private static bool? cachedAvailable;

        public static bool IsLibraryAvailable()
        {
            if (cachedAvailable.HasValue)
                return cachedAvailable.Value;
            try
            {
                cachedAvailable = lp_asr_is_available() != 0;
            }
            catch (DllNotFoundException)
            {
                cachedAvailable = false;
            }
            catch (EntryPointNotFoundException)
            {
                cachedAvailable = false;
            }
            return cachedAvailable.Value;
        }

        public static string GetVersion()
        {
            if (!IsLibraryAvailable())
                return string.Empty;
            var ptr = lp_asr_version();
            return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringAnsi(ptr) ?? string.Empty;
        }

        public static IntPtr LoadFile(string modelPath)
        {
            if (string.IsNullOrWhiteSpace(modelPath) || !IsLibraryAvailable())
                return IntPtr.Zero;
            return lp_asr_load_file(modelPath);
        }

        public static IntPtr LoadMemory(byte[] modelBytes)
        {
            if (modelBytes == null || modelBytes.Length == 0 || !IsLibraryAvailable())
                return IntPtr.Zero;
            return lp_asr_load_memory(modelBytes, modelBytes.Length);
        }

        public static bool IsMultilingual(IntPtr context)
        {
            if (context == IntPtr.Zero || !IsLibraryAvailable())
                return false;
            return lp_asr_is_multilingual(context) != 0;
        }

        public static void Free(IntPtr context)
        {
            if (context == IntPtr.Zero || !IsLibraryAvailable())
                return;
            lp_asr_free(context);
        }

        public static int Transcribe(
            IntPtr context,
            float[] pcm16kMono,
            int sampleCount,
            string language,
            string initialPrompt,
            int threads,
            out string text,
            out float avgProb,
            out float noSpeechProb)
        {
            text = string.Empty;
            avgProb = 0f;
            noSpeechProb = 1f;
            if (context == IntPtr.Zero || pcm16kMono == null || sampleCount <= 0 || !IsLibraryAvailable())
                return -1;

            var boundedCount = Math.Min(sampleCount, pcm16kMono.Length);
            var langBytes = NullTerminatedUtf8(string.IsNullOrWhiteSpace(language) ? "auto" : language);
            var promptBytes = string.IsNullOrWhiteSpace(initialPrompt) ? null : NullTerminatedUtf8(initialPrompt);
            var outBuffer = new byte[1024];

            var byteLen = lp_asr_transcribe(
                context,
                pcm16kMono,
                boundedCount,
                langBytes,
                promptBytes,
                threads,
                outBuffer,
                outBuffer.Length,
                out avgProb,
                out noSpeechProb);

            if (byteLen > 0)
            {
                var safeLen = Math.Min(byteLen, outBuffer.Length - 1);
                text = Encoding.UTF8.GetString(outBuffer, 0, safeLen).Trim();
            }
            return byteLen;
        }

        public static string GetLastError()
        {
            if (!IsLibraryAvailable())
                return "Native ASR library is not installed.";
            var ptr = lp_asr_last_error();
            return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
        }

        private static byte[] NullTerminatedUtf8(string value)
        {
            var raw = Encoding.UTF8.GetBytes(value);
            var result = new byte[raw.Length + 1];
            Buffer.BlockCopy(raw, 0, result, 0, raw.Length);
            return result;
        }
    }
}
