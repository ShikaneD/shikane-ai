using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShikaneAI.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveArtifactEntityMappings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Legacy artifact tables contain user data and are intentionally preserved.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Keep legacy artifacts unavailable even if this metadata-only change is rolled back.
        }
    }
}
