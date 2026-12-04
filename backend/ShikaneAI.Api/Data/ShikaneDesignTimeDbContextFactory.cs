using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ShikaneAI.Api.Data;

public sealed class ShikaneDesignTimeDbContextFactory : IDesignTimeDbContextFactory<ShikaneDbContext>
{
    public ShikaneDbContext CreateDbContext(string[] args)
    {
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{environment}.json", optional: true)
            .AddEnvironmentVariables()
            .Build();
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            connectionString = "Server=localhost;Database=ShikaneAI_DesignTime;Integrated Security=True;Encrypt=False;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<ShikaneDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new ShikaneDbContext(options);
    }
}
