using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserManagement : Migration
    {
        /// <summary>Kullanıcı yönetimi verisi varken geri alma, davetleri, erişim kararlarını ve olayları sessizce siler.</summary>
        public const string DownGuardMessage =
            "Kullanıcı yönetimi verisi (davet, erişimi kapalı kullanıcı ya da kullanıcı olayı) var; geri alma veri kaybettirir.";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true
            );

            migrationBuilder.AddColumn<int>(
                name: "session_version",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 1
            );

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "users",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u
            );

            migrationBuilder.AddColumn<int>(
                name: "owners_version",
                table: "organizations",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "organizations",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u
            );

            migrationBuilder.AddColumn<string>(
                name: "from_role",
                table: "event_log",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "to_role",
                table: "event_log",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "user_invitations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(
                        type: "character varying(256)",
                        maxLength: 256,
                        nullable: false
                    ),
                    full_name = table.Column<string>(
                        type: "character varying(200)",
                        maxLength: 200,
                        nullable: false
                    ),
                    role = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                    token_hash = table.Column<string>(
                        type: "character(64)",
                        fixedLength: true,
                        maxLength: 64,
                        nullable: false
                    ),
                    expires_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    invited_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    accepted_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    accepted_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_invitations", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_invitations_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "fk_user_invitations_users_accepted_user_id",
                        column: x => x.accepted_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "fk_user_invitations_users_invited_by",
                        column: x => x.invited_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_user_invitations_accepted_user_id",
                table: "user_invitations",
                column: "accepted_user_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_user_invitations_email",
                table: "user_invitations",
                column: "email"
            );

            migrationBuilder.CreateIndex(
                name: "ix_user_invitations_invited_by",
                table: "user_invitations",
                column: "invited_by"
            );

            migrationBuilder.CreateIndex(
                name: "ix_user_invitations_organization_id",
                table: "user_invitations",
                column: "organization_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_user_invitations_token_hash",
                table: "user_invitations",
                column: "token_hash",
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM event_log WHERE entity_type IN ('user', 'user_invitation'))
                        OR EXISTS (SELECT 1 FROM user_invitations)
                        OR EXISTS (SELECT 1 FROM users WHERE NOT is_active) THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.DropTable(name: "user_invitations");

            migrationBuilder.DropColumn(name: "is_active", table: "users");

            migrationBuilder.DropColumn(name: "session_version", table: "users");

            migrationBuilder.DropColumn(name: "xmin", table: "users");

            migrationBuilder.DropColumn(name: "owners_version", table: "organizations");

            migrationBuilder.DropColumn(name: "xmin", table: "organizations");

            migrationBuilder.DropColumn(name: "from_role", table: "event_log");

            migrationBuilder.DropColumn(name: "to_role", table: "event_log");
        }
    }
}
