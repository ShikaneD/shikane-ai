using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShikaneAI.Api.Data.Migrations;

public partial class ApplicationWideOwnership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.Conversations', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.Conversations', N'OwnerUserId') IS NULL
                ALTER TABLE dbo.Conversations ADD OwnerUserId nvarchar(450) NULL;
            IF OBJECT_ID(N'dbo.Projects', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.Projects', N'OwnerUserId') IS NULL
                ALTER TABLE dbo.Projects ADD OwnerUserId nvarchar(450) NULL;
            IF OBJECT_ID(N'dbo.Messages', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.Messages', N'OwnerUserId') IS NULL
                ALTER TABLE dbo.Messages ADD OwnerUserId nvarchar(450) NULL;
            IF OBJECT_ID(N'dbo.Artifacts', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.Artifacts', N'OwnerUserId') IS NULL
                ALTER TABLE dbo.Artifacts ADD OwnerUserId nvarchar(450) NULL;
            IF OBJECT_ID(N'dbo.ArtifactVersions', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.ArtifactVersions', N'OwnerUserId') IS NULL
                ALTER TABLE dbo.ArtifactVersions ADD OwnerUserId nvarchar(450) NULL;
            IF OBJECT_ID(N'dbo.ConversationArtifacts', N'U') IS NOT NULL
               AND COL_LENGTH(N'dbo.ConversationArtifacts', N'OwnerUserId') IS NULL
                ALTER TABLE dbo.ConversationArtifacts ADD OwnerUserId nvarchar(450) NULL;

            IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NOT NULL
            BEGIN
                IF OBJECT_ID(N'dbo.Conversations', N'U') IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Conversations_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Conversations ADD CONSTRAINT FK_Conversations_AspNetUsers_OwnerUserId
                        FOREIGN KEY (OwnerUserId) REFERENCES dbo.AspNetUsers(Id) ON DELETE SET NULL;
                IF OBJECT_ID(N'dbo.Projects', N'U') IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Projects_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Projects ADD CONSTRAINT FK_Projects_AspNetUsers_OwnerUserId
                        FOREIGN KEY (OwnerUserId) REFERENCES dbo.AspNetUsers(Id) ON DELETE SET NULL;
                IF OBJECT_ID(N'dbo.Messages', N'U') IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Messages_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Messages ADD CONSTRAINT FK_Messages_AspNetUsers_OwnerUserId
                        FOREIGN KEY (OwnerUserId) REFERENCES dbo.AspNetUsers(Id) ON DELETE SET NULL;
                IF OBJECT_ID(N'dbo.Artifacts', N'U') IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Artifacts_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Artifacts ADD CONSTRAINT FK_Artifacts_AspNetUsers_OwnerUserId
                        FOREIGN KEY (OwnerUserId) REFERENCES dbo.AspNetUsers(Id) ON DELETE SET NULL;
                IF OBJECT_ID(N'dbo.ArtifactVersions', N'U') IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ArtifactVersions_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.ArtifactVersions ADD CONSTRAINT FK_ArtifactVersions_AspNetUsers_OwnerUserId
                        FOREIGN KEY (OwnerUserId) REFERENCES dbo.AspNetUsers(Id) ON DELETE SET NULL;
                IF OBJECT_ID(N'dbo.ConversationArtifacts', N'U') IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ConversationArtifacts_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.ConversationArtifacts ADD CONSTRAINT FK_ConversationArtifacts_AspNetUsers_OwnerUserId
                        FOREIGN KEY (OwnerUserId) REFERENCES dbo.AspNetUsers(Id) ON DELETE SET NULL;
            END;

            IF OBJECT_ID(N'dbo.Conversations', N'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Conversations_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Conversations'))
                CREATE INDEX IX_Conversations_OwnerUserId ON dbo.Conversations(OwnerUserId);
            IF OBJECT_ID(N'dbo.Projects', N'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Projects_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Projects'))
                CREATE INDEX IX_Projects_OwnerUserId ON dbo.Projects(OwnerUserId);
            IF OBJECT_ID(N'dbo.Messages', N'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Messages_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Messages'))
                CREATE INDEX IX_Messages_OwnerUserId ON dbo.Messages(OwnerUserId);
            IF OBJECT_ID(N'dbo.Artifacts', N'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Artifacts_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Artifacts'))
                CREATE INDEX IX_Artifacts_OwnerUserId ON dbo.Artifacts(OwnerUserId);
            IF OBJECT_ID(N'dbo.ArtifactVersions', N'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ArtifactVersions_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.ArtifactVersions'))
                CREATE INDEX IX_ArtifactVersions_OwnerUserId ON dbo.ArtifactVersions(OwnerUserId);
            IF OBJECT_ID(N'dbo.ConversationArtifacts', N'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConversationArtifacts_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.ConversationArtifacts'))
                CREATE INDEX IX_ConversationArtifacts_OwnerUserId ON dbo.ConversationArtifacts(OwnerUserId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.Conversations', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Conversations_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Conversations DROP CONSTRAINT FK_Conversations_AspNetUsers_OwnerUserId;
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Conversations_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Conversations'))
                    DROP INDEX IX_Conversations_OwnerUserId ON dbo.Conversations;
                IF COL_LENGTH(N'dbo.Conversations', N'OwnerUserId') IS NOT NULL
                    ALTER TABLE dbo.Conversations DROP COLUMN OwnerUserId;
            END;
            IF OBJECT_ID(N'dbo.Projects', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Projects_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Projects DROP CONSTRAINT FK_Projects_AspNetUsers_OwnerUserId;
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Projects_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Projects'))
                    DROP INDEX IX_Projects_OwnerUserId ON dbo.Projects;
                IF COL_LENGTH(N'dbo.Projects', N'OwnerUserId') IS NOT NULL
                    ALTER TABLE dbo.Projects DROP COLUMN OwnerUserId;
            END;
            IF OBJECT_ID(N'dbo.Messages', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Messages_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Messages DROP CONSTRAINT FK_Messages_AspNetUsers_OwnerUserId;
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Messages_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Messages'))
                    DROP INDEX IX_Messages_OwnerUserId ON dbo.Messages;
                IF COL_LENGTH(N'dbo.Messages', N'OwnerUserId') IS NOT NULL
                    ALTER TABLE dbo.Messages DROP COLUMN OwnerUserId;
            END;
            IF OBJECT_ID(N'dbo.Artifacts', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Artifacts_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.Artifacts DROP CONSTRAINT FK_Artifacts_AspNetUsers_OwnerUserId;
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Artifacts_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.Artifacts'))
                    DROP INDEX IX_Artifacts_OwnerUserId ON dbo.Artifacts;
                IF COL_LENGTH(N'dbo.Artifacts', N'OwnerUserId') IS NOT NULL
                    ALTER TABLE dbo.Artifacts DROP COLUMN OwnerUserId;
            END;
            IF OBJECT_ID(N'dbo.ArtifactVersions', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ArtifactVersions_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.ArtifactVersions DROP CONSTRAINT FK_ArtifactVersions_AspNetUsers_OwnerUserId;
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ArtifactVersions_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.ArtifactVersions'))
                    DROP INDEX IX_ArtifactVersions_OwnerUserId ON dbo.ArtifactVersions;
                IF COL_LENGTH(N'dbo.ArtifactVersions', N'OwnerUserId') IS NOT NULL
                    ALTER TABLE dbo.ArtifactVersions DROP COLUMN OwnerUserId;
            END;
            IF OBJECT_ID(N'dbo.ConversationArtifacts', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ConversationArtifacts_AspNetUsers_OwnerUserId')
                    ALTER TABLE dbo.ConversationArtifacts DROP CONSTRAINT FK_ConversationArtifacts_AspNetUsers_OwnerUserId;
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConversationArtifacts_OwnerUserId' AND object_id = OBJECT_ID(N'dbo.ConversationArtifacts'))
                    DROP INDEX IX_ConversationArtifacts_OwnerUserId ON dbo.ConversationArtifacts;
                IF COL_LENGTH(N'dbo.ConversationArtifacts', N'OwnerUserId') IS NOT NULL
                    ALTER TABLE dbo.ConversationArtifacts DROP COLUMN OwnerUserId;
            END;
            """);
    }
}
