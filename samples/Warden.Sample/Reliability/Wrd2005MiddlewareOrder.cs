using Microsoft.AspNetCore.Builder;

namespace Warden.Sample.Reliability;

/// <summary>
/// WRD2005: middleware added after the authorization middleware that it has to run before. Requests then reach
/// authorization with no signed-in user, and every [Authorize] endpoint answers 401; or CORS headers are missing
/// from the responses authorization rejects, so the browser hides the real error.
/// </summary>
public static class Wrd2005MiddlewareOrder
{
    // ---- Reported ----

    public static void AuthenticationTooLate(WebApplication app)
    {
        app.UseRouting();
        app.UseAuthorization();
        app.UseAuthentication(); // expect: WRD2005
    }

    public static void CorsTooLate(WebApplication app)
    {
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseCors(); // expect: WRD2005
    }

    // ---- Not reported ----

    public static void InOrder(WebApplication app)
    {
        app.UseRouting();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
    }
}
