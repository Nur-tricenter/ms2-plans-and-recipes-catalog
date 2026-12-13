using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Nur.Tricenter.Access.Catalog;

namespace Catalog.Tests.IntegrationTest.Setup
{
    /// <summary>
    /// The test-only credential the integration suite signs its bearer tokens with, and the token
    /// factory that mints them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this exists.</b> The catalog authenticates. <c>Startup.ConfigureServices</c> calls the
    /// shared kernel's <c>AddSecurity</c>, which registers the JWT bearer scheme and one
    /// authorization policy per permission, and that call THROWS when the signing key is missing:
    /// <c>Jwt:SecretKey has no value</c>. A test host therefore cannot even boot until a key is
    /// supplied. This file supplies one — a test-only one.
    /// </para>
    /// <para>
    /// <b>Why the key is not a secret.</b> It is a literal in test code, on purpose. The real signing
    /// key is shared between the identity service and every service that validates its tokens; it
    /// belongs in an environment variable or a git-ignored local file, never in a tracked file. The
    /// tracked <c>src/Catalog.App/appsettings.json</c> therefore declares no <c>Jwt</c> section at
    /// all, and <c>TrackedConfigurationTests</c> guards that. This key signs tokens that only ever
    /// reach a host running inside the test process: it grants nothing on any real deployment.
    /// <para>
    /// Requiring it to be supplied from the environment would make a fresh clone fail its own test
    /// suite, and make CI depend on a secret that protects nothing. The literal keeps the suite
    /// hermetic, and <see cref="TestJwtIsolationTests"/> is the machine-enforced half of that
    /// promise: it walks the whole repository and fails the build if this key appears in ANY file
    /// other than the one that defines it — a compose file, a deployment manifest, a script, or a
    /// file that does not exist yet.
    /// </para>
    /// <para>
    /// <b>How the policies read the token.</b> The kernel registers one policy per permission, and
    /// each policy asserts that the caller's scopes contain the permission. The scopes come from
    /// <c>ClaimsPrincipal.FindAll("scope")</c> — that LITERAL claim name — and each claim's value is
    /// split on spaces and compared with <c>StringComparer.Ordinal</c>. The startup sets
    /// <c>MapInboundClaims = false</c> precisely so the claim keeps the name <c>scope</c> instead of
    /// being rewritten to a WS-Federation URI, which would leave a perfectly valid token that
    /// authorizes nothing. So one <c>scope</c> claim holding the permissions separated by spaces
    /// satisfies every policy at once.
    /// </para>
    /// </remarks>
    public static class TestJwt
    {
        /// <summary>
        /// The signing key the test host is configured with and the test client signs with.
        /// </summary>
        /// <remarks>
        /// 64 characters, so the UTF-8 bytes comfortably exceed the 256 bits HS256 requires: the
        /// kernel turns the key into a <c>SymmetricSecurityKey</c>, and a key shorter than that
        /// would make the bearer handler refuse the token with a confusing "signature validation
        /// failed" instead of an honest one.
        /// </remarks>
        public const string SecretKey = "catalog-integration-tests-signing-key-do-not-use-outside-the-test-suite";

        /// <summary>
        /// Issuer the test host validates and the test token claims. They must be the same string:
        /// the kernel binds <c>ValidateIssuer</c> and <c>ValidateAudience</c> to their strict default
        /// (true), so a mismatch is a 401 on every request rather than a configuration error.
        /// </summary>
        public const string ValidIssuer = "catalog-integration-tests";

        /// <inheritdoc cref="ValidIssuer"/>
        public const string ValidAudience = "catalog-integration-tests";

        /// <summary>
        /// The account the token speaks for.
        /// </summary>
        /// <remarks>
        /// The meal-plan controller reads the author from the <c>sub</c> claim, and the handler
        /// REFUSES a plan whose author is <see cref="Guid.Empty"/> — an unauthenticated caller has no
        /// author to attribute the plan to. A real GUID here is therefore not cosmetic: it is what
        /// makes <c>POST /api/v1/meal-plans</c> answer 200 instead of 400.
        /// </remarks>
        public static readonly Guid Subject = Guid.Parse("11111111-1111-1111-1111-111111111111");

        /// <summary>
        /// The scopes the token carries: every catalog permission, space separated.
        /// </summary>
        /// <remarks>
        /// The kernel's policies compare with <c>StringComparer.Ordinal</c> against the exact
        /// permission constant, so the values are taken from the kernel rather than typed here: a
        /// hand-written copy would drift from the kernel the first time it renames a scope, and the
        /// failure would read as a permission bug rather than a stale string.
        /// <para>
        /// <c>PermissionsList</c> and not <c>PlatformPermissions.All</c>: the wildcard is what identity
        /// EXPANDS into the concrete list at login, so a token never carries it literally. A token
        /// holding <c>platform:*</c> would authorize nothing here.
        /// </para>
        /// </remarks>
        public static string Scopes => string.Join(' ', CatalogPermission.PermissionsList);

        /// <summary>
        /// Mints a bearer token the test host accepts.
        /// </summary>
        /// <remarks>
        /// Signed with the same key, issuer and audience the host is configured with, because the
        /// kernel validates all three. The token carries a <c>scope</c> claim (the policies' input),
        /// a <c>sub</c> claim (the meal plan's author) and a validity window that starts slightly in
        /// the past, so a clock skew between the test process and the host cannot make a perfectly
        /// good token look expired.
        /// </remarks>
        public static string CreateToken()
        {
            var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SecretKey));
            var now = DateTime.UtcNow;

            var descriptor = new SecurityTokenDescriptor
            {
                Issuer = ValidIssuer,
                Audience = ValidAudience,
                IssuedAt = now.AddMinutes(-1),
                NotBefore = now.AddMinutes(-1),
                Expires = now.AddHours(1),
                SigningCredentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256),
                Claims = new Dictionary<string, object>
                {
                    ["scope"] = Scopes,
                    ["sub"] = Subject.ToString()
                }
            };

            var handler = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false };
            return handler.CreateToken(descriptor);
        }
    }
}
