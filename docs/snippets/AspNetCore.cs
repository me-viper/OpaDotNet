// ReSharper disable RedundantUsingDirective

#pragma warning disable CS0105

using System.Diagnostics.Metrics;
using System.Net;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

#region AspNetUsings

using System.Security.Claims;
using System.Text.Json;

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using OpaDotNet.Compilation.Cli;
using OpaDotNet.Extensions.AspNetCore;

#endregion

#region AspNetCustomHandlerUsings

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OpaDotNet.Extensions.AspNetCore;

#endregion

#pragma warning restore CS0105

namespace Snippets;

public partial class DocSamples
{
    #region AspNetResourceInput

    public record ResourcePolicyInput(string Resource);

    #endregion

    [Fact]
    public async Task AspNetQuickStart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        string[] args = [];

        #region AspNetQuickStartServices

        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddOpaAuthorization(cfg =>
            {
                // Compile .rego sources by shelling out to the `opa` CLI.
                cfg.AddCompiler<RegoCliCompiler>();

                // Compile a directory of .rego files on startup.
                cfg.AddFileSystemPolicySource();

                cfg.AddConfiguration(p =>
                    {
                        // Directory with .rego files.
                        p.PolicyBundlePath = "./aspnet";

                        // Pass user claims as `input.claims`.
                        p.IncludeClaimsInHttpRequest = true;
                    }
                    );

                // Pass `Path` as `input.path`, `Method` as `input.method` etc.
                cfg.AddJsonOptions(p => p.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
            }
            );

        builder.Services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie();

        builder.Services.AddAuthorization();

        #endregion

        #region AspNetResourceHandler

        // Must be registered after AddOpaAuthorization to keep the default OpaPolicyHandler.
        builder.Services.AddSingleton<IAuthorizationHandler, OpaPolicyHandler<ResourcePolicyInput>>();

        #endregion

        builder.WebHost.UseTestServer();

        #region AspNetQuickStartApp

        await using var app = builder.Build();

        app.UseAuthentication();
        app.UseAuthorization();

        // Evaluates the `allow` rule in the `example` package.
        app.MapGet("/hello", [OpaPolicyAuthorize("example", "allow")]() => "Hi!");

        #endregion

        #region AspNetAuthorizeAttribute

        app.MapGet("/hello2", [Authorize("Opa/example/allow")]() => "Hi!");

        #endregion

        #region AspNetRequireUser

        // Anonymous users are rejected regardless of the policy decision.
        app.MapGet("/hello/user", [Authorize, OpaPolicyAuthorize("example", "allow")]() => "Hi!");

        // Policy checks user claims, so it's never satisfied for anonymous users.
        app.MapGet("/admin", [OpaPolicyAuthorize("example", "is_admin")]() => "Hi, admin!");

        #endregion

        #region AspNetImperative

        app.MapGet(
            "/resource/{name}",
            async ([FromServices] IAuthorizationService authorization, ClaimsPrincipal user, string name) =>
            {
                var result = await authorization.AuthorizeAsync(
                    user,
                    new ResourcePolicyInput(name),
                    "Opa/example/check_resource"
                    );

                return result.Succeeded ? Results.Ok($"Got access to {name}") : Results.StatusCode(403);
            }
            );

        #endregion

        app.MapGet(
            "/login/{role}",
            (string role) => Results.SignIn(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", role)], "test")),
                authenticationScheme: CookieAuthenticationDefaults.AuthenticationScheme
                )
            );

        var metrics = new Dictionary<string, long>();
        using var listener = new MeterListener();

        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == "OpaDotNet.Extensions.AspNetCore")
                l.EnableMeasurementEvents(instrument);
        };

        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            {
                var policy = tags.Length > 0 ? tags[0].Value : null;

                lock (metrics)
                {
                    var key = $"{instrument.Name}:{policy}";
                    metrics[key] = metrics.GetValueOrDefault(key) + value;
                }
            }
            );

        listener.Start();

        await app.StartAsync(cancellationToken);

        using var client = app.GetTestClient();

        async Task<HttpStatusCode> GetAsync(string path, string? cookie = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);

            if (cookie != null)
                request.Headers.Add("Cookie", cookie);

            using var response = await client.SendAsync(request, cancellationToken);
            return response.StatusCode;
        }

        async Task<string> LoginAsync(string role)
        {
            using var response = await client.GetAsync($"/login/{role}", cancellationToken);
            return response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        }

        var admin = await LoginAsync("admin");
        var guest = await LoginAsync("guest");

        // Anonymous user is allowed.
        Assert.Equal(HttpStatusCode.OK, await GetAsync("/hello"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync("/hello2"));

        // Anonymous user is redirected to the login page.
        Assert.Equal(HttpStatusCode.Redirect, await GetAsync("/hello/user"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync("/hello/user", guest));

        Assert.Equal(HttpStatusCode.Redirect, await GetAsync("/admin"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync("/admin", admin));

        Assert.Equal(HttpStatusCode.OK, await GetAsync("/resource/allowed"));
        Assert.Equal(HttpStatusCode.Forbidden, await GetAsync("/resource/other"));

        listener.RecordObservableInstruments();

        lock (metrics)
        {
            Assert.True(metrics["opadotnet_policies_allowed:example/allow"] >= 3);
            Assert.True(metrics["opadotnet_policies_denied:example/is_admin"] >= 1);
            Assert.True(metrics["opadotnet_compilations_succeeded:"] >= 1);
            Assert.True(metrics.ContainsKey("opadotnet_evaluator_instances:"));
        }
    }

    [Fact]
    public async Task AspNetConfigurationSource()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder();

        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["policies:p1:package"] = "example",
                ["policies:p1:data.yaml"] = "admin: alice",
                ["policies:p1:source"] = """
                    package example

                    # METADATA
                    # entrypoint: true
                    allow if {
                      input.user == data.example.admin
                    }
                    """,
            }
            );

        builder.Services.AddOpaAuthorization(cfg =>
            {
                cfg.AddCompiler<RegoCliCompiler>();

                #region AspNetConfigurationSource

                cfg.AddConfigurationPolicySource(builder.Configuration.GetSection("policies"));

                #endregion

                #region AspNetPolicyInput

                cfg.AddConfiguration(p =>
                    {
                        // Forward custom X- headers.
                        p.AllowedHeaders.Add("^X-.*");
                        p.IncludeClaimsInHttpRequest = true;
                    }
                    );

                #endregion

                #region AspNetJsonNaming

                cfg.AddJsonOptions(p => p.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);

                #endregion
            }
            );

        builder.Services.AddAuthentication();
        builder.WebHost.UseTestServer();

        await using var app = builder.Build();
        await app.StartAsync(cancellationToken);

        var service = app.Services.GetRequiredService<IOpaPolicyService>();

        Assert.True(await service.EvaluatePredicate(new { User = "alice" }, "example/allow", cancellationToken));
        Assert.False(await service.EvaluatePredicate(new { User = "bob" }, "example/allow", cancellationToken));
    }

    #region AspNetCustomHandler

    public record DenyReason(string? Reason);

    public record PolicyResult
    {
        public DenyReason[] Deny { get; init; } = [];
    }

    public class CustomPolicyHandler(
        IOpaPolicyService service,
        IOptions<OpaAuthorizationOptions> options,
        ILogger<CustomPolicyHandler> logger) : OpaPolicyHandler(service, options, logger)
    {
        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            OpaPolicyRequirement requirement,
            IHttpRequestPolicyInput resource)
        {
            var result = await Service.Evaluate<IHttpRequestPolicyInput, PolicyResult>(resource, requirement.Entrypoint);

            if (result.Deny.Length == 0)
                context.Succeed(requirement);
            else
                Logger.LogDebug("Denied: {Reasons}", string.Join("\n", result.Deny.Select(p => p.Reason)));
        }
    }

    #endregion

    [Fact]
    public async Task AspNetCustomHandler()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder();

        #region AspNetCustomHandlerRegister

        // Must be registered before AddOpaAuthorization to replace the default OpaPolicyHandler.
        builder.Services.AddSingleton<IAuthorizationHandler, CustomPolicyHandler>();

        #endregion

        builder.Services.AddOpaAuthorization(cfg =>
            {
                cfg.AddCompiler<RegoCliCompiler>();
                cfg.AddFileSystemPolicySource();
                cfg.AddConfiguration(p => p.PolicyBundlePath = "./aspnet-reasons");
                cfg.AddJsonOptions(p => p.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
            }
            );

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
        builder.Services.AddAuthorization();
        builder.WebHost.UseTestServer();

        await using var app = builder.Build();

        app.UseAuthentication();
        app.UseAuthorization();
        app.MapMethods("/", ["GET", "POST"], [OpaPolicyAuthorize("reasons", null)]() => "Hi!");

        await app.StartAsync(cancellationToken);

        using var client = app.GetTestClient();
        using var allowed = await client.GetAsync("/", cancellationToken);
        using var denied = await client.PostAsync("/", null, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
    }
}