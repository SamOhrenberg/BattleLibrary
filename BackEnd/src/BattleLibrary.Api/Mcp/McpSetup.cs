using System.Security.Claims;
using System.Text;
using BattleLibrary.Api.Auth;
using BattleLibrary.Api.OAuth;
using BattleLibrary.Domain.OAuth;
using BattleLibrary.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using ModelContextProtocol.Protocol;

namespace BattleLibrary.Api.Mcp;

public static class McpSetup
{
    public const string Path = "/mcp";
    public const string Scheme = "McpBearer";
    public const string Policy = "mcp";

    private const string Instructions =
        "The Battle Library is a tabletop wargaming companion (Warhammer 40,000 and Kill Team). " +
        "These tools return the signed-in player's army lists, logged games, live game sessions, " +
        "and friends. Use list_* tools to find ids, then get_* tools for detail. Army lists are freeform: " +
        "every unit field is text the player typed, with no rules data behind it. " +
        "list_game_systems explains each game system key: its stat columns, weapon types, battle sizes and labels. " +
        "If the player allowed editing, create_army_list, update_army_list, set_detachment, add_unit, update_unit, set_stat_line, set_warlord, attach_unit, embark_unit and save_preset are also listed; " +
        "use them to type units in, for example from photos of datasheets. " +
        "Rules packs are the player's notes on an army's rules (rules, stratagems, enhancements, detachments, turn checklist lines) that a list prints " +
        "on its reference sheet; a list can use several, in priority order. list_rules_packs, get_rules_pack and check_rules_pack read them, and with " +
        "editing allowed create_rules_pack, update_rules_pack, set_pack_rule, set_pack_rules, set_stratagem, set_stratagems, set_pack_enhancement, " +
        "set_pack_enhancements, set_pack_detachment and use_rules_pack write them. " +
        "The only things these tools can delete are rules pack contents and whole packs: remove_pack_rule, remove_stratagem, remove_pack_enhancement, " +
        "remove_pack_detachment, remove_checklist_line and delete_rules_pack. Lists, units, games and everything else can't be deleted here. " +
        "For transparency, the app permanently marks every list these tools show as AI read, and every list they change as AI edited.";

    public static void AddBattleLibraryMcp(this IServiceCollection services, AuthenticationBuilder auth, JwtOptions jwt)
    {
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "battle-library", Title = "The Battle Library", Version = "1.0.0" };
                options.ServerInstructions = Instructions;
            })
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<BattleLibraryTools>()
            .WithTools<BattleLibraryEditTools>()
            .WithTools<BattleLibraryPackTools>()
            // Read-only connections only see the read-only tools.
            .WithRequestFilters(filters => filters.AddListToolsFilter(next => async (context, ct) =>
            {
                var result = await next(context, ct);
                if (!CanEdit(context.User))
                {
                    result.Tools = [.. result.Tools.Where(t => t.Annotations?.ReadOnlyHint == true)];
                }
                return result;
            }));

        auth.AddJwtBearer(Scheme, options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = OAuthOptions.McpAudience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
                // 401s carry the protected-resource metadata pointer from the MCP handler.
                options.ForwardChallenge = McpAuthenticationDefaults.AuthenticationScheme;
                options.Events = new JwtBearerEvents { OnTokenValidated = RequireLiveGrant };
            })
            .AddMcp(options =>
            {
                options.Events.OnResourceMetadataRequest = context =>
                {
                    var http = context.HttpContext;
                    var issuer = OAuthEndpoints.Issuer(http, http.RequestServices.GetRequiredService<IOptions<OAuthOptions>>().Value);
                    context.ResourceMetadata = new ProtectedResourceMetadata
                    {
                        Resource = $"{issuer}{Path}",
                        AuthorizationServers = [issuer],
                        ScopesSupported = [OAuthRules.McpReadScope, OAuthRules.McpWriteScope],
                        BearerMethodsSupported = ["header"],
                        ResourceName = "The Battle Library",
                    };
                    return Task.CompletedTask;
                };
            });

        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(Scheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => OAuthRules.HasScope(context.User.FindFirstValue("scope"), OAuthRules.McpReadScope)));
    }

    // Only MCP access tokens carry a grant id.
    public static bool IsAssistant(ClaimsPrincipal principal) => principal.HasClaim(c => c.Type == "grant_id");

    // Whether the player let this connection edit.
    public static bool CanEdit(ClaimsPrincipal? user) =>
        OAuthRules.HasScope(user?.FindFirstValue("scope"), OAuthRules.McpWriteScope);

    public static void MapBattleLibraryMcp(this WebApplication app) =>
        app.MapMcp(Path)
            .RequireAuthorization(Policy)
            .RequireCors(OAuthEndpoints.PublicCorsPolicy);

    // Disconnecting an app in the UI revokes its grant; access tokens stop working at once.
    private static async Task RequireLiveGrant(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (!Guid.TryParse(principal?.FindFirstValue("grant_id"), out var grantId)
            || !Guid.TryParse(principal?.FindFirstValue("sub"), out var userId))
        {
            context.Fail("Token is missing its grant.");
            return;
        }
        var db = context.HttpContext.RequestServices.GetRequiredService<BattleLibraryDbContext>();
        var live = await db.OAuthGrants.AnyAsync(
            g => g.Id == grantId && g.UserId == userId && g.RevokedAt == null, context.HttpContext.RequestAborted);
        if (!live)
        {
            context.Fail("Grant was revoked.");
        }
    }
}
