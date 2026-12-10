using Microsoft.AspNetCore.Http;

namespace Muster.Features.Serve;

// headers every response carries, refused ones included. the page loads only its own files;
// data: images are there because the favicon is redrawn as a data: svg
public static class SecurityHeaders
{
    public const string CONTENT_SECURITY_POLICY = "default-src 'self'; img-src 'self' data:";
    const string NO_SNIFF = "nosniff";
    const string NO_REFERRER = "no-referrer";

    public static RequestDelegate Wrap(RequestDelegate next) => context =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = CONTENT_SECURITY_POLICY;
        headers.XContentTypeOptions = NO_SNIFF;
        headers["Referrer-Policy"] = NO_REFERRER;
        return next(context);
    };
}
