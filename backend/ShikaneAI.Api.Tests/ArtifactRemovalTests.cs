using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ShikaneAI.Api.Data;
using Xunit;

namespace ShikaneAI.Api.Tests;

public sealed class ArtifactRemovalTests
{
    [Fact]
    public void FreshSchemaOmitsArtifactsAndUpgradeDoesNotDropLegacyTables()
    {
        var options = new DbContextOptionsBuilder<ShikaneDbContext>()
            .UseSqlServer("Server=localhost;Database=ShikaneAI_Test;TrustServerCertificate=True")
            .Options;
        using var db = new ShikaneDbContext(options);

        var freshSchema = db.Database.GenerateCreateScript();
        Assert.DoesNotContain("[Artifacts]", freshSchema, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("[ArtifactVersions]", freshSchema, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("[ConversationArtifacts]", freshSchema, StringComparison.OrdinalIgnoreCase);

        var migrationScript = db.GetService<IMigrator>().GenerateScript(
            "20261203114647_ApplicationWideOwnership",
            "20261203132508_RemoveArtifactEntityMappings");
        Assert.DoesNotContain("DROP TABLE", migrationScript, StringComparison.OrdinalIgnoreCase);
    }
}
