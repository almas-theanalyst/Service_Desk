using System.Text.Json.Serialization;
using AMS.Api.Common.Auth;
using AMS.Api.Common.Configuration;
using AMS.Api.Common.Development;
using AMS.Api.Common.Health;
using AMS.Api.Common.Modules;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Security;
using AMS.Api.Common.Time;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOptions<AmsOptions>()
    .Bind(builder.Configuration.GetSection(AmsOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

// Enums cross the wire as names, not ordinals.
//
// Every enum in this system is already persisted as a string
// (HasConversion<string>()), so an integer on the wire was the odd one out: the
// same value had two representations, and the fragile one faced the clients.
// Inserting a member into WorkingCondition or TransferType shifts every ordinal
// after it, and nothing fails — the mobile app keeps sending 2 and the server
// keeps accepting it, now meaning something else. A name either matches or is
// rejected outright.
//
// Numbers are strict for the same reason. ASP.NET Core's web defaults allow an
// integer to arrive as "5" as well as 5, and the OpenAPI document faithfully
// reports that as type ["integer","string"] — which means every generated
// client types every id as `string | number` and every screen casts. The
// leniency buys nothing here: no client of this API sends quoted numbers, and
// the ambiguity is paid for on every field of every response forever.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddAmsTime();
builder.Services.AddAmsAuth(builder.Configuration);
builder.Services.AddAmsSecurity(builder.Configuration);
builder.Services.AddAmsPersistence(builder.Configuration);
builder.Services.AddAmsHealthChecks();
builder.Services.AddAmsModules(builder.Configuration);

WebApplication app = builder.Build();

// Before anything serves a request. A database behind this build starts
// perfectly well and then returns 500 from whichever endpoints happen to touch
// a missing column, while every other screen works — which reads as "some pages
// are broken" and is found one screen at a time.
await app.ApplyAmsMigrationsAsync();

// Reference data (capabilities, roles, status lookups) is not sample data —
// endpoints fail without it, so it is seeded in every environment. The sample
// branches and assets are gated on Development inside the seeder.
await SeedRunner.RunAsync(app);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
}

app.UseAmsSecurityHeaders();
app.UseHttpsRedirection();
app.UseCors(SecurityRegistrationExtensions.WebClientCors);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAmsHealthChecks();
app.MapAmsModules();

await app.RunAsync();

/// <summary>
/// Exposed so integration tests can drive the host through <c>WebApplicationFactory</c>.
/// </summary>
public partial class Program;
