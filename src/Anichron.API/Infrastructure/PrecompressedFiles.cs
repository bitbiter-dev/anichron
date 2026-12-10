using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;
using System.Diagnostics.CodeAnalysis;

namespace Anichron.API.Infrastructure;

internal static class PrecompressedFiles
{
    private const string brotli = "br";
    private const string gzip = "gzip";
    private const string brotliSuffix = ".br";
    private const string gzipSuffix = ".gz";
    private const string anyCoding = "*";

    internal static bool IsCopy(PathString path) => IsCopy(path.Value);

    internal static void ServeAcceptedCopy(HttpContext context, IFileProvider webRoot)
    {
        var path = context.Request.Path.Value;
        var hasBrotli = webRoot.GetFileInfo(path + brotliSuffix).Exists;
        var hasGzip = webRoot.GetFileInfo(path + gzipSuffix).Exists;
        if (!hasBrotli && !hasGzip)
            return;

        context.Response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
        var accepted = context.Request.GetTypedHeaders().AcceptEncoding;
        if (hasBrotli && Allows(accepted, brotli))
            Serve(context, path + brotliSuffix, brotli);
        else if (hasGzip && Allows(accepted, gzip))
            Serve(context, path + gzipSuffix, gzip);
    }

    private static bool Allows(IList<StringWithQualityHeaderValue> accepted, string coding)
    {
        var entry = accepted.FirstOrDefault(value => value.Value.Equals(coding, StringComparison.OrdinalIgnoreCase))
            ?? accepted.FirstOrDefault(value => value.Value.Equals(anyCoding, StringComparison.Ordinal));
        return entry is not null && (entry.Quality ?? 1) > 0;
    }

    private static void Serve(HttpContext context, string copy, string coding)
    {
        context.Request.Path = copy;
        context.Response.Headers.ContentEncoding = coding;
    }

    private static bool IsCopy(string? path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, brotliSuffix, StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, gzipSuffix, StringComparison.OrdinalIgnoreCase);
    }

    internal sealed class ContentTypes : IContentTypeProvider
    {
        private readonly FileExtensionContentTypeProvider originals = new();

        public bool TryGetContentType(string subpath, [MaybeNullWhen(false)] out string contentType)
            => originals.TryGetContentType(
                IsCopy(subpath) ? Path.ChangeExtension(subpath, null) : subpath,
                out contentType);
    }
}
