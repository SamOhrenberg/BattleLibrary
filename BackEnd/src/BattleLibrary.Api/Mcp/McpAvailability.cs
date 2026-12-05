using BattleLibrary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BattleLibrary.Api.Mcp;

// MCP is on only when the Mcp:Enabled setting (MCP_ENABLED in compose) and the
// admin's switch both allow it. When off, every MCP and OAuth route is a 404.
public static class McpAvailability
{
    private static readonly PathString[] Paths =
    [
        McpSetup.Path, "/oauth", "/api/oauth",
        "/.well-known/oauth-authorization-server", "/.well-known/oauth-protected-resource",
    ];

    public static bool AllowedByServer(IConfiguration config) => config.GetValue("Mcp:Enabled", true);

    public static async Task<bool> IsEnabledAsync(IConfiguration config, BattleLibraryDbContext db, CancellationToken ct) =>
        AllowedByServer(config)
        && (await db.AppSettings.Select(s => (bool?)s.McpEnabled).FirstOrDefaultAsync(ct) ?? true);

    public static IApplicationBuilder UseMcpSwitch(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            if (Paths.Any(p => http.Request.Path.StartsWithSegments(p)))
            {
                var config = http.RequestServices.GetRequiredService<IConfiguration>();
                var db = http.RequestServices.GetRequiredService<BattleLibraryDbContext>();
                if (!await IsEnabledAsync(config, db, http.RequestAborted))
                {
                    http.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }
            await next(http);
        });
}
