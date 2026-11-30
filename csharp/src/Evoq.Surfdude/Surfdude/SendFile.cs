namespace Evoq.Surfdude
{
    using System;
    using System.IO;
    using System.Text;

    /// <summary>
    /// A file to send through a form field that takes one, such as a photo. Put it in the send model like any
    /// other value, and the control's own enctype decides how it is sent: a <c>multipart/form-data</c> control
    /// sends it as a file part.
    /// </summary>
    /// <example>
    /// <code>
    /// .ThenSubmit("add-photo", new { kind = "front", file = SendFile.FromPath("front.jpg") })
    /// </code>
    /// </example>
    public sealed class SendFile
    {
        /// <param name="name">The file name sent with the part, such as front.jpg.</param>
        /// <param name="data">The file's bytes.</param>
        /// <param name="contentType">The media type sent with the part. Null or empty means it is worked out from the bytes, then the name.</param>
        public SendFile(string name, byte[] data, string contentType = null)
        {
            this.Name = name ?? throw new ArgumentNullException(nameof(name));
            this.Data = data ?? throw new ArgumentNullException(nameof(data));
            this.ContentType = string.IsNullOrEmpty(contentType) ? Sniff(data, name) : contentType;
        }

        public string Name { get; }

        public byte[] Data { get; }

        /// <summary>The media type sent with the part.</summary>
        public string ContentType { get; }

        /// <summary>Makes a file from bytes already in memory.</summary>
        public static SendFile FromBytes(string name, byte[] data, string contentType = null)
        {
            return new SendFile(name, data, contentType);
        }

        /// <summary>Reads a file from disk and names it after the last element of its path. A missing file throws <see cref="FileNotFoundException"/>, which names the path.</summary>
        public static SendFile FromPath(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            return new SendFile(Path.GetFileName(path), File.ReadAllBytes(path));
        }

        //

        private static string Sniff(byte[] data, string name)
        {
            if (StartsWith(data, 0xFF, 0xD8, 0xFF))
            {
                return "image/jpeg";
            }

            if (StartsWith(data, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A))
            {
                return "image/png";
            }

            if (StartsWith(data, (byte)'G', (byte)'I', (byte)'F', (byte)'8'))
            {
                return "image/gif";
            }

            if (StartsWith(data, (byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-'))
            {
                return "application/pdf";
            }

            if (data.Length >= 12 && Encoding.ASCII.GetString(data, 0, 4) == "RIFF" && Encoding.ASCII.GetString(data, 8, 4) == "WEBP")
            {
                return "image/webp";
            }

            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".txt":
                    return "text/plain";
                case ".json":
                    return "application/json";
                default:
                    return "application/octet-stream";
            }
        }

        private static bool StartsWith(byte[] data, params byte[] prefix)
        {
            if (data.Length < prefix.Length)
            {
                return false;
            }

            for (int i = 0; i < prefix.Length; i++)
            {
                if (data[i] != prefix[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
