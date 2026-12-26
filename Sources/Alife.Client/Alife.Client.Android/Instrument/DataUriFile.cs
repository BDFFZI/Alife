using System.Text;

namespace Alife.Client.Android;

readonly record struct DataUriFile(string MimeType, string FileName, byte[] Content)
{
    const int MaxContentLength = 32 * 1024 * 1024;
    const int MaxFileNameLength = 120;
    const string DefaultFileName = "alife-file";

    public static bool TryParse(string? url, string? contentDisposition, string? hintMime, out DataUriFile file)
    {
        file = default;
        if (url == null || url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) == false)
            return false;

        int comma = url.IndexOf(',');
        if (comma < 5)
            return false;

        string[] metadata = url[5..comma].Split(';');
        string rawMime = metadata[0].Trim();
        if (rawMime.Length == 0)
            rawMime = hintMime ?? "text/plain";
        string mime = NormalizeMime(rawMime);

        string? fileName = null;
        bool base64 = false;
        for (int i = 1; i < metadata.Length; i++)
        {
            string parameter = metadata[i].Trim();
            if (parameter.StartsWith("name=", StringComparison.OrdinalIgnoreCase) && parameter.Length > 5)
                fileName = Uri.UnescapeDataString(parameter[5..]);
            if (parameter.Equals("base64", StringComparison.OrdinalIgnoreCase))
            {
                base64 = true;
                break;
            }
        }

        int offset = comma + 1;
        byte[] content;
        if (base64)
        {
            if ((long)url.Length - offset > (MaxContentLength + 2) / 3 * 4 + 4096)
                return false;
            ReadOnlySpan<char> encoded = url.AsSpan(offset);
            if (encoded.IndexOf('%') >= 0)
            {
                string unescaped;
                try
                {
                    unescaped = Uri.UnescapeDataString(url[offset..]);
                }
                catch (UriFormatException)
                {
                    return false;
                }
                encoded = unescaped;
            }
            if (encoded.Length % 4 != 0)
                return false;
            int padding = encoded.Length >= 2 && encoded[^1] == '='
                ? (encoded[^2] == '=' ? 2 : 1)
                : 0;
            int size = encoded.Length / 4 * 3 - padding;
            content = new byte[size];
            if (Convert.TryFromBase64Chars(encoded, content, out int written) == false || written != size)
                return false;
        }
        else
        {
            if ((long)url.Length - offset > (long)MaxContentLength * 3)
                return false;
            try
            {
                content = Encoding.UTF8.GetBytes(Uri.UnescapeDataString(url[offset..]));
            }
            catch (UriFormatException)
            {
                return false;
            }
        }
        if (content.Length > MaxContentLength)
            return false;

        file = new DataUriFile(mime, SafeFileName(fileName ?? ReadFileName(contentDisposition)), content);
        return true;
    }

    static string NormalizeMime(string value)
    {
        string mime = value.Trim().ToLowerInvariant();
        int semicolon = mime.IndexOf(';');
        if (semicolon >= 0)
            mime = mime[..semicolon].Trim();
        int slash = mime.IndexOf('/');
        if (slash <= 0 || slash != mime.LastIndexOf('/') || slash == mime.Length - 1)
            return "application/octet-stream";
        foreach (char character in mime)
        {
            if (char.IsAsciiLetterOrDigit(character) ||
                character is '!' or '#' or '$' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~' or '/')
                continue;
            return "application/octet-stream";
        }
        return mime;
    }

    static string SafeFileName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return DefaultFileName;
        string name = value.Replace('\\', '/');
        int separator = name.LastIndexOf('/');
        if (separator >= 0)
            name = name[(separator + 1)..];

        StringBuilder builder = new(name.Length);
        foreach (char character in name)
        {
            if (char.IsControl(character) ||
                character is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
                builder.Append('_');
            else
                builder.Append(character);
        }
        string result = builder.ToString().Trim().TrimEnd('.');
        if (result.Length == 0 || result == "." || result == "..")
            return DefaultFileName;
        if (result.Length <= MaxFileNameLength)
            return result;

        string extension = Path.GetExtension(result);
        if (extension.Length > 20)
            extension = "";
        string stem = extension.Length > 0 ? result[..^extension.Length] : result;
        int limit = Math.Max(1, MaxFileNameLength - extension.Length);
        if (stem.Length > limit)
        {
            if (char.IsHighSurrogate(stem[limit - 1]))
                limit--;
            stem = stem[..limit];
        }
        stem = stem.TrimEnd('.', ' ', '_');
        return stem.Length == 0 ? DefaultFileName : stem + extension;
    }

    static string? ReadFileName(string? contentDisposition)
    {
        if (string.IsNullOrWhiteSpace(contentDisposition))
            return null;
        string? plain = null;
        string? extended = null;
        int start = 0;
        bool quoted = false;
        for (int index = 0; index <= contentDisposition.Length; index++)
        {
            if (index < contentDisposition.Length)
            {
                char character = contentDisposition[index];
                if (character == '"' && (index == 0 || contentDisposition[index - 1] != '\\'))
                {
                    quoted = !quoted;
                    continue;
                }
                if (character != ';' || quoted)
                    continue;
            }

            string segment = contentDisposition[start..index];
            start = index + 1;
            int equals = segment.IndexOf('=');
            if (equals <= 0)
                continue;
            string key = segment[..equals].Trim();
            string value = segment[(equals + 1)..].Trim();
            if (key.Equals("filename*", StringComparison.OrdinalIgnoreCase))
                extended = DecodeExtendedFileName(value);
            else if (key.Equals("filename", StringComparison.OrdinalIgnoreCase))
                plain = Unquote(value);
        }
        return string.IsNullOrWhiteSpace(extended) ? plain : extended;
    }

    static string DecodeExtendedFileName(string value)
    {
        string text = value.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
            text = text[1..^1];
        int firstQuote = text.IndexOf('\'');
        if (firstQuote < 0)
            return text;
        int secondQuote = text.IndexOf('\'', firstQuote + 1);
        if (secondQuote < 0)
            return text;
        string encoded = text[(secondQuote + 1)..];
        try
        {
            return Uri.UnescapeDataString(encoded);
        }
        catch (UriFormatException)
        {
            return encoded;
        }
    }

    static string Unquote(string value)
    {
        string text = value.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
            text = text[1..^1];
        if (text.Contains('\\') == false)
            return text;
        StringBuilder builder = new(text.Length);
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] == '\\' && index + 1 < text.Length)
                index++;
            builder.Append(text[index]);
        }
        return builder.ToString();
    }
}
