using System.Reflection;

namespace AMS.ArchitectureTests;

/// <summary>
/// docs/03DATABASEEFCORESTANDARDS.md §1 — conventions that must hold in every
/// module's entities, checked across all sixteen rather than trusted to
/// sixteen separate reviews.
/// </summary>
public sealed class PersistenceConventionTests
{
    private const string RowVersion = "RowVersion";

    /// <summary>
    /// Rule 7a. A nullable CLR property produces a nullable column, and R2-14
    /// made every rowversion column NOT NULL because the value is always
    /// generated. Caught here at build time rather than by the schema-parity
    /// check after a migration has already been written.
    /// </summary>
    [Fact]
    public void RowVersion_is_never_nullable()
    {
        var context = new NullabilityInfoContext();
        var violations = new List<string>();

        foreach (var module in Solution.ModuleAssemblies)
        {
            // Compiler-generated types (anonymous types inside migrations)
            // carry a RowVersion of generic parameter type and are not ours.
            foreach (var type in module.GetTypes().Where(t => !IsCompilerGenerated(t)))
            {
                var property = type.GetProperty(RowVersion, BindingFlags.Public | BindingFlags.Instance);

                if (property is null)
                {
                    continue;
                }

                if (property.PropertyType != typeof(byte[]))
                {
                    violations.Add($"{type.FullName}.{RowVersion} is {property.PropertyType.Name}, expected byte[]");
                    continue;
                }

                if (context.Create(property).ReadState == NullabilityState.Nullable)
                {
                    violations.Add($"{type.FullName}.{RowVersion} is declared byte[]? and must be byte[]");
                }
            }
        }

        violations.ShouldBeEmpty(
            "RowVersion must be `public byte[] RowVersion { get; set; } = [];` — never byte[]. "
            + "R2-14 declared these columns NOT NULL (03 §1 rule 7a).");
    }

    private static bool IsCompilerGenerated(Type type) =>
        type.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false)
        || type.Name.StartsWith('<');

    /// <summary>
    /// R2-1: SQL Server forbids a rowversion column on a system-versioned
    /// table, so the five temporal entities use SysStartTime instead. An entity
    /// carrying both would not deploy.
    /// </summary>
    [Fact]
    public void The_five_temporal_entities_have_no_RowVersion_property()
    {
        var temporal = new[] { "Employee", "Asset", "Contract", "SlaPolicy", "LocationOperationalHour" };
        var violations = new List<string>();

        foreach (var module in Solution.ModuleAssemblies)
        {
            foreach (var type in module.GetTypes().Where(t => temporal.Contains(t.Name, StringComparer.Ordinal)))
            {
                if (type.GetProperty(RowVersion, BindingFlags.Public | BindingFlags.Instance) is not null)
                {
                    violations.Add(type.FullName!);
                }
            }
        }

        violations.ShouldBeEmpty(
            "A system-versioned entity declared RowVersion. SQL Server forbids it (R2-1); "
            + "SysStartTime is the concurrency token on those five tables.");
    }

    /// <summary>
    /// docs/03 §1 rule 4: instants are UTC and named <c>*OnUtc</c>. A
    /// DateTime property named otherwise is either a local time nobody can
    /// interpret later, or a name that lies.
    /// </summary>
    [Fact]
    public void DateTime_properties_are_named_OnUtc_or_Date()
    {
        var violations = new List<string>();

        foreach (var module in Solution.ModuleAssemblies)
        {
            foreach (var type in module.GetTypes().Where(t => t.Namespace?.Contains(".Domain", StringComparison.Ordinal) == true))
            {
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    var isInstant = property.PropertyType == typeof(DateTime)
                                 || property.PropertyType == typeof(DateTime?);

                    if (isInstant && !property.Name.EndsWith("OnUtc", StringComparison.Ordinal))
                    {
                        violations.Add($"{type.Name}.{property.Name}");
                    }
                }
            }
        }

        violations.ShouldBeEmpty(
            "A DateTime property is not named *OnUtc. Instants are UTC and say so (03 §1 rule 4); "
            + "a genuine calendar date should be DateOnly, and a wall-clock time TimeOnly.");
    }
}
