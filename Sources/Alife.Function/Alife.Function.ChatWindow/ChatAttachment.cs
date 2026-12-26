namespace Alife.Function.ChatWindow;

sealed record ChatAttachment(string Id, string FileName, string FilePath, long Size, bool IsImage, string? PreviewDataUri, bool IsFolder = false, string? MimeType = null);
