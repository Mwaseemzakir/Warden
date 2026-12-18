namespace Warden.Tests;

/// <summary>
/// Minimal copies of library types, with the same namespaces and signatures as the real ones, so the tests
/// do not download Entity Framework Core, Dapper or ASP.NET Core.
/// </summary>
internal static class Stubs
{
    public const string EntityFrameworkCore = """
        namespace Microsoft.EntityFrameworkCore
        {
            using System.Collections;
            using System.Collections.Generic;
            using System.Linq;
            using System.Linq.Expressions;
            using System.Threading;
            using System.Threading.Tasks;

            public abstract class DbSet<TEntity> : IQueryable<TEntity> where TEntity : class
            {
                public abstract System.Type ElementType { get; }
                public abstract Expression Expression { get; }
                public abstract IQueryProvider Provider { get; }
                public abstract IEnumerator<TEntity> GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                public virtual TEntity Find(params object[] keyValues) => null;
                public virtual ValueTask<TEntity> FindAsync(params object[] keyValues) => default;
                public virtual void Add(TEntity entity) { }
                public virtual ValueTask<object> AddAsync(TEntity entity) => default;
                public virtual void AddRange(IEnumerable<TEntity> entities) { }
                public virtual void Update(TEntity entity) { }
                public virtual void Attach(TEntity entity) { }
                public virtual void Remove(TEntity entity) { }
                public virtual void RemoveRange(IEnumerable<TEntity> entities) { }
                public virtual void RemoveRange(params TEntity[] entities) { }
            }

            public static class EntityFrameworkQueryableExtensions
            {
                public static Task<List<T>> ToListAsync<T>(this IQueryable<T> source, CancellationToken cancellationToken = default) => null;
                public static Task<T> FirstOrDefaultAsync<T>(this IQueryable<T> source, Expression<System.Func<T, bool>> predicate, CancellationToken cancellationToken = default) => null;
                public static Task<bool> AnyAsync<T>(this IQueryable<T> source, Expression<System.Func<T, bool>> predicate, CancellationToken cancellationToken = default) => null;
                public static Task<int> ExecuteDeleteAsync<T>(this IQueryable<T> source, CancellationToken cancellationToken = default) => null;
                public static int ExecuteDelete<T>(this IQueryable<T> source) => 0;
                public static Task<T> FirstAsync<T>(this IQueryable<T> source, Expression<System.Func<T, bool>> predicate, CancellationToken cancellationToken = default) => null;
                public static Task<int> CountAsync<T>(this IQueryable<T> source, Expression<System.Func<T, bool>> predicate, CancellationToken cancellationToken = default) => null;
                public static Query.IIncludableQueryable<T, P> Include<T, P>(this IQueryable<T> source, Expression<System.Func<T, P>> navigationPropertyPath) where T : class => null;
                public static IQueryable<T> Include<T>(this IQueryable<T> source, string navigationPropertyPath) where T : class => null;
                public static Query.IIncludableQueryable<T, P> ThenInclude<T, TPrevious, P>(this Query.IIncludableQueryable<T, IEnumerable<TPrevious>> source, Expression<System.Func<TPrevious, P>> navigationPropertyPath) where T : class => null;
                public static Query.IIncludableQueryable<T, P> ThenInclude<T, TPrevious, P>(this Query.IIncludableQueryable<T, TPrevious> source, Expression<System.Func<TPrevious, P>> navigationPropertyPath) where T : class => null;
                public static IQueryable<T> AsNoTracking<T>(this IQueryable<T> source) where T : class => null;
            }

            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class DbFunctionAttribute : System.Attribute { }
        }

        namespace Microsoft.EntityFrameworkCore.Query
        {
            using System.Linq;

            public interface IIncludableQueryable<out TEntity, out TProperty> : IQueryable<TEntity> { }
        }

        namespace System.ComponentModel.DataAnnotations.Schema
        {
            [System.AttributeUsage(System.AttributeTargets.Property)]
            public sealed class NotMappedAttribute : System.Attribute { }
        }
        """;

    public const string EntityFrameworkCoreRelational = """
        namespace Microsoft.EntityFrameworkCore
        {
            using System.Linq;

            public static class RelationalQueryableExtensions
            {
                public static IQueryable<T> FromSqlRaw<T>(this DbSet<T> source, string sql, params object[] parameters) where T : class => null;
                public static IQueryable<T> AsSplitQuery<T>(this IQueryable<T> source) where T : class => null;
                public static IQueryable<T> AsSingleQuery<T>(this IQueryable<T> source) where T : class => null;
            }
        }
        """;

    public const string Dapper = """
        namespace Dapper
        {
            using System.Collections.Generic;
            using System.Data;
            using System.Threading.Tasks;

            public static class SqlMapper
            {
                public static IEnumerable<T> Query<T>(this IDbConnection cnn, string sql, object param = null, IDbTransaction transaction = null) => null;
                public static Task<IEnumerable<T>> QueryAsync<T>(this IDbConnection cnn, string sql, object param = null, IDbTransaction transaction = null) => null;
                public static int Execute(this IDbConnection cnn, string sql, object param = null, IDbTransaction transaction = null) => 0;
            }

            public readonly struct CommandDefinition
            {
                public CommandDefinition(string commandText, object parameters = null) { }
            }
        }
        """;

    public const string SqlClient = """
        namespace Microsoft.Data.SqlClient
        {
            using System.Data;
            using System.Data.Common;

            public sealed class SqlCommand : DbCommand
            {
                public SqlCommand() { }
                public SqlCommand(string cmdText) { }
                public SqlCommand(string cmdText, SqlConnection connection) { }
                public override string CommandText { get; set; }
                public override int CommandTimeout { get; set; }
                public override CommandType CommandType { get; set; }
                public override bool DesignTimeVisible { get; set; }
                public override UpdateRowSource UpdatedRowSource { get; set; }
                protected override DbConnection DbConnection { get; set; }
                protected override DbParameterCollection DbParameterCollection => null;
                protected override DbTransaction DbTransaction { get; set; }
                public override void Cancel() { }
                public override int ExecuteNonQuery() => 0;
                public override object ExecuteScalar() => null;
                public override void Prepare() { }
                protected override DbParameter CreateDbParameter() => null;
                protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => null;
            }

            public abstract class SqlConnection : DbConnection { }
        }
        """;

    public const string AspNetCoreCors = """
        namespace Microsoft.AspNetCore.Cors.Infrastructure
        {
            using System;

            public class CorsPolicyBuilder
            {
                public CorsPolicyBuilder SetIsOriginAllowed(Func<string, bool> isOriginAllowed) => this;
                public CorsPolicyBuilder AllowCredentials() => this;
                public CorsPolicyBuilder AllowAnyHeader() => this;
                public CorsPolicyBuilder AllowAnyMethod() => this;
                public CorsPolicyBuilder WithOrigins(params string[] origins) => this;
            }

            public class CorsOptions
            {
                public void AddPolicy(string name, Action<CorsPolicyBuilder> configurePolicy) { }
                public void AddDefaultPolicy(Action<CorsPolicyBuilder> configurePolicy) { }
            }
        }
        """;

    public const string IdentityModelTokens = """
        namespace Microsoft.IdentityModel.Tokens
        {
            using System.Collections.Generic;

            public delegate string IssuerValidator(string issuer, object securityToken, TokenValidationParameters validationParameters);
            public delegate bool AudienceValidator(IEnumerable<string> audiences, object securityToken, TokenValidationParameters validationParameters);

            public class TokenValidationParameters
            {
                public bool ValidateIssuer { get; set; } = true;
                public bool ValidateAudience { get; set; } = true;
                public bool ValidateLifetime { get; set; } = true;
                public bool ValidateIssuerSigningKey { get; set; }
                public bool RequireExpirationTime { get; set; } = true;
                public bool RequireSignedTokens { get; set; } = true;
                public string ValidIssuer { get; set; }
                public IssuerValidator IssuerValidator { get; set; }
                public AudienceValidator AudienceValidator { get; set; }
            }

            public abstract class SecurityKey { }

            public class SymmetricSecurityKey : SecurityKey
            {
                public SymmetricSecurityKey(byte[] key) { }
            }
        }
        """;

    public const string EntityFrameworkCoreContext = """
        namespace Microsoft.EntityFrameworkCore
        {
            using System.Threading;
            using System.Threading.Tasks;

            public enum EntityState { Detached, Unchanged, Deleted, Modified, Added }

            public class EntityEntry
            {
                public EntityState State { get; set; }
            }

            public class DbContext : System.IDisposable
            {
                public virtual void Add(object entity) { }
                public virtual void Update(object entity) { }
                public virtual void Attach(object entity) { }
                public virtual void RemoveRange(System.Collections.Generic.IEnumerable<object> entities) { }
                public virtual EntityEntry Entry(object entity) => null;
                public virtual void Dispose() { }
                public virtual int SaveChanges() => 0;
                public virtual int SaveChanges(bool acceptAllChangesOnSuccess) => 0;
                public virtual Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => null;
            }

            public class DbContextOptionsBuilder
            {
                public virtual DbContextOptionsBuilder EnableSensitiveDataLogging(bool sensitiveDataLoggingEnabled = true) => this;
                public virtual DbContextOptionsBuilder EnableDetailedErrors(bool detailedErrorsEnabled = true) => this;
                public virtual DbContextOptionsBuilder UseSqlServer(string connectionString) => this;
            }
        }
        """;

    public const string AspNetCoreBuilder = """
        namespace Microsoft.AspNetCore.Builder
        {
            public interface IApplicationBuilder { }

            public static class DeveloperExceptionPageExtensions
            {
                public static IApplicationBuilder UseDeveloperExceptionPage(this IApplicationBuilder app) => app;
            }

            public static class ExceptionHandlerExtensions
            {
                public static IApplicationBuilder UseExceptionHandler(this IApplicationBuilder app, string errorHandlingPath) => app;
            }

            public static class AuthAppBuilderExtensions
            {
                public static IApplicationBuilder UseAuthentication(this IApplicationBuilder app) => app;
            }

            public static class AuthorizationAppBuilderExtensions
            {
                public static IApplicationBuilder UseAuthorization(this IApplicationBuilder app) => app;
            }

            public static class CorsMiddlewareExtensions
            {
                public static IApplicationBuilder UseCors(this IApplicationBuilder app) => app;
                public static IApplicationBuilder UseCors(this IApplicationBuilder app, string policyName) => app;
            }

            public static class EndpointRoutingApplicationBuilderExtensions
            {
                public static IApplicationBuilder UseRouting(this IApplicationBuilder app) => app;
            }

            public sealed class WebApplication : IApplicationBuilder
            {
                public Microsoft.AspNetCore.Hosting.IWebHostEnvironment Environment { get; }
            }

            public sealed class WebApplicationBuilder
            {
                public Microsoft.AspNetCore.Hosting.IWebHostEnvironment Environment { get; }
            }

            public class ForwardedHeadersOptions
            {
                public System.Collections.Generic.IList<System.Net.IPAddress> KnownProxies { get; } = new System.Collections.Generic.List<System.Net.IPAddress>();
                public System.Collections.Generic.IList<Microsoft.AspNetCore.HttpOverrides.IPNetwork> KnownNetworks { get; } = new System.Collections.Generic.List<Microsoft.AspNetCore.HttpOverrides.IPNetwork>();
                public System.Collections.Generic.IList<System.Net.IPNetwork> KnownIPNetworks { get; } = new System.Collections.Generic.List<System.Net.IPNetwork>();
            }
        }

        namespace Microsoft.AspNetCore.HttpOverrides
        {
            public class IPNetwork
            {
                public IPNetwork(System.Net.IPAddress prefix, int prefixLength) { }
            }
        }

        namespace Microsoft.AspNetCore.Hosting
        {
            public interface IWebHostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment { }
        }

        namespace Microsoft.AspNetCore.Authentication.JwtBearer
        {
            public class JwtBearerOptions
            {
                public bool RequireHttpsMetadata { get; set; } = true;
                public string Authority { get; set; }
            }
        }

        namespace Microsoft.Extensions.Hosting
        {
            public interface IHostEnvironment
            {
                string EnvironmentName { get; }
            }

            public static class HostEnvironmentEnvExtensions
            {
                public static bool IsDevelopment(this IHostEnvironment hostEnvironment) => false;
            }
        }
        """;

    public const string DependencyInjection = """
        namespace Microsoft.Extensions.DependencyInjection
        {
            using System;

            public interface IServiceCollection { }

            public static class ServiceCollectionServiceExtensions
            {
                public static IServiceCollection AddSingleton<TService, TImplementation>(this IServiceCollection services) where TService : class where TImplementation : class, TService => services;
                public static IServiceCollection AddSingleton<TService>(this IServiceCollection services) where TService : class => services;
                public static IServiceCollection AddSingleton<TService>(this IServiceCollection services, Func<IServiceProvider, TService> implementationFactory) where TService : class => services;
                public static IServiceCollection AddSingleton<TService>(this IServiceCollection services, TService implementationInstance) where TService : class => services;
                public static IServiceCollection AddSingleton(this IServiceCollection services, Type serviceType, Type implementationType) => services;
                public static IServiceCollection AddScoped<TService, TImplementation>(this IServiceCollection services) where TService : class where TImplementation : class, TService => services;
            }

            public static class ServiceCollectionHostedServiceExtensions
            {
                public static IServiceCollection AddHostedService<THostedService>(this IServiceCollection services) where THostedService : class, Microsoft.Extensions.Hosting.IHostedService => services;
            }

            public interface IServiceScopeFactory { }
        }

        namespace Microsoft.Extensions.Hosting
        {
            public interface IHostedService { }

            public abstract class BackgroundService : IHostedService { }
        }
        """;

    /// <summary>MVC controllers, Razor Pages, minimal APIs and the HTTP abstractions.</summary>
    public const string AspNetCoreWeb = """
        namespace Microsoft.Extensions.Primitives
        {
            public readonly struct StringValues
            {
                public static implicit operator string(StringValues values) => null;
                public override string ToString() => null;
            }
        }

        namespace Microsoft.AspNetCore.Http
        {
            using System;
            using System.Threading.Tasks;
            using Microsoft.Extensions.Primitives;

            public interface IResult { }

            public interface IQueryCollection
            {
                StringValues this[string key] { get; }
            }

            public interface IFormCollection
            {
                StringValues this[string key] { get; }
            }

            public abstract class HttpRequest
            {
                public abstract IQueryCollection Query { get; }
                public abstract IFormCollection Form { get; }
            }

            public abstract class HttpResponse
            {
                public virtual void Redirect(string location) { }
                public abstract void Redirect(string location, bool permanent);
            }

            public abstract class HttpContext
            {
                public abstract HttpRequest Request { get; }
                public abstract HttpResponse Response { get; }
            }

            public static class HttpResponseWritingExtensions
            {
                public static Task WriteAsync(this HttpResponse response, string text) => null;
            }

            public static class Results
            {
                public static IResult Redirect(string url, bool permanent = false, bool preserveMethod = false) => null;
                public static IResult LocalRedirect(string localUrl, bool permanent = false, bool preserveMethod = false) => null;
                public static IResult Problem(string detail = null, string instance = null, int? statusCode = null, string title = null) => null;
                public static IResult BadRequest(object error = null) => null;
                public static IResult Ok(object value = null) => null;
                public static IResult Json(object data) => null;
            }
        }

        namespace Microsoft.AspNetCore.Routing
        {
            public interface IEndpointRouteBuilder { }
        }

        namespace Microsoft.AspNetCore.Builder
        {
            using System;
            using Microsoft.AspNetCore.Routing;

            public static class EndpointRouteBuilderExtensions
            {
                public static object MapGet(this IEndpointRouteBuilder endpoints, string pattern, Delegate handler) => null;
                public static object MapPost(this IEndpointRouteBuilder endpoints, string pattern, Delegate handler) => null;
                public static object MapPut(this IEndpointRouteBuilder endpoints, string pattern, Delegate handler) => null;
            }
        }

        namespace Microsoft.AspNetCore.Mvc
        {
            using System;
            using Microsoft.AspNetCore.Http;

            public interface IActionResult { }

            public interface IUrlHelper
            {
                bool IsLocalUrl(string url);
            }

            public class ProblemDetails
            {
                public string Title { get; set; }
                public string Detail { get; set; }
            }

            public class ObjectResult : IActionResult
            {
                public ObjectResult(object value) { }
            }

            public class RedirectResult : IActionResult
            {
                public RedirectResult(string url) { }
            }

            public class LocalRedirectResult : IActionResult
            {
                public LocalRedirectResult(string localUrl) { }
            }

            [AttributeUsage(AttributeTargets.Parameter)]
            public sealed class FromServicesAttribute : Attribute { }

            [AttributeUsage(AttributeTargets.Parameter)]
            public sealed class FromBodyAttribute : Attribute { }

            [AttributeUsage(AttributeTargets.Property)]
            public sealed class BindPropertyAttribute : Attribute { }

            [AttributeUsage(AttributeTargets.Method)]
            public sealed class NonActionAttribute : Attribute { }

            public abstract class ControllerBase
            {
                public HttpRequest Request { get; }
                public HttpResponse Response { get; }
                public IUrlHelper Url { get; set; }
                public virtual IActionResult Redirect(string url) => null;
                public virtual IActionResult RedirectPermanent(string url) => null;
                public virtual IActionResult LocalRedirect(string localUrl) => null;
                public virtual IActionResult LocalRedirectPermanent(string localUrl) => null;
                public virtual IActionResult Ok(object value) => null;
                public virtual IActionResult NoContent() => null;
                public virtual IActionResult BadRequest(object error) => null;
                public virtual IActionResult NotFound(object value) => null;
                public virtual IActionResult StatusCode(int statusCode, object value) => null;
                public virtual IActionResult Problem(string detail = null, string instance = null, int? statusCode = null, string title = null) => null;
            }

            public abstract class Controller : ControllerBase { }
        }

        namespace Microsoft.AspNetCore.Mvc.RazorPages
        {
            using Microsoft.AspNetCore.Mvc;

            public abstract class PageModel
            {
                public IUrlHelper Url { get; set; }
                public virtual IActionResult Redirect(string url) => null;
                public virtual IActionResult LocalRedirect(string localUrl) => null;
                public virtual IActionResult Page() => null;
            }
        }
        """;
}
