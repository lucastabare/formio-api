using System.Text.RegularExpressions;
using Formio.Infrastructure.Persistencia;
using MediatR;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Formio.Application.UnitTests;

/// <summary>
/// El modelo de EF tiene que declarar las mismas claves foráneas que los scripts de Formio.Db: si falta una, EF no sabe
/// en qué orden insertar padre e hijo en un mismo SaveChanges y MySQL rechaza el INSERT (el bug del primer deploy).
/// </summary>
public sealed partial class ModeloEfTests
{
    public sealed record ClaveForanea(string Tabla, string Columna, string TablaReferida, string AlBorrar);

    [Fact]
    public void Las_claves_foraneas_del_modelo_son_las_de_los_scripts_sql()
    {
        ClavesDelModelo().Should().BeEquivalentTo(ClavesDeLosScripts());
    }

    [Fact]
    public void Los_scripts_declaran_las_claves_esperadas() =>
        ClavesDeLosScripts().Should().HaveCount(32)
            .And.Contain(new ClaveForanea("Perfiles", "UsuarioId", "Usuarios", "CASCADE"))
            .And.Contain(new ClaveForanea("Pesajes", "UsuarioId", "Usuarios", "CASCADE"))
            .And.Contain(new ClaveForanea("Usuarios", "ProfeId", "Usuarios", "SET NULL"))
            .And.Contain(new ClaveForanea("UsuarioRoles", "RolId", "Roles", "RESTRICT"));

    private static List<ClaveForanea> ClavesDelModelo()
    {
        var opciones = new DbContextOptionsBuilder<FormioDbContext>().UseSqlite("Data Source=:memory:").Options;
        using var db = new FormioDbContext(opciones, Substitute.For<IPublisher>());
        return db.Model.GetEntityTypes()
            .SelectMany(t => t.GetForeignKeys())
            .Select(fk => new ClaveForanea(
                fk.DeclaringEntityType.GetTableName()!,
                fk.Properties.Single().GetColumnName(),
                fk.PrincipalEntityType.GetTableName()!,
                fk.DeleteBehavior switch
                {
                    DeleteBehavior.Cascade or DeleteBehavior.ClientCascade => "CASCADE",
                    DeleteBehavior.SetNull => "SET NULL",
                    _ => "RESTRICT"
                }))
            .ToList();
    }

    private static List<ClaveForanea> ClavesDeLosScripts()
    {
        var tablas = Path.Combine(RaizDelRepo(), "src", "Formio.Db", "Tables");
        var claves = new List<ClaveForanea>();
        foreach (var archivo in Directory.GetFiles(tablas, "*.sql"))
        {
            var sql = File.ReadAllText(archivo);
            var tabla = TablaCreada().Match(sql).Groups[1].Value;
            claves.AddRange(Foranea().Matches(sql).Select(m => new ClaveForanea(
                tabla,
                m.Groups["columna"].Value,
                m.Groups["referida"].Value,
                m.Groups["accion"].Value.ToUpperInvariant() switch
                {
                    "CASCADE" => "CASCADE",
                    "SET NULL" => "SET NULL",
                    _ => "RESTRICT" // sin ON DELETE, NO ACTION y RESTRICT son lo mismo en MySQL/InnoDB
                })));
        }

        return claves;
    }

    private static string RaizDelRepo()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "Formio.sln")))
        {
            directorio = directorio.Parent;
        }

        return directorio?.FullName ?? throw new InvalidOperationException("No se encontró Formio.sln");
    }

    [GeneratedRegex(@"CREATE TABLE IF NOT EXISTS `(\w+)`")]
    private static partial Regex TablaCreada();

    [GeneratedRegex(@"FOREIGN KEY \(`(?<columna>\w+)`\) REFERENCES `(?<referida>\w+)` \(`Id`\)(?: ON DELETE (?<accion>CASCADE|SET NULL|RESTRICT|NO ACTION))?", RegexOptions.IgnoreCase)]
    private static partial Regex Foranea();
}
