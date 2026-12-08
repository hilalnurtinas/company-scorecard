using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQuoteTransitionsAndEventLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "closed_date",
                table: "quotes",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "closing_note",
                table: "quotes",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "loss_reason",
                table: "quotes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "sent_date",
                table: "quotes",
                type: "date",
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "event_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityAlwaysColumn
                        ),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                    from_status = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: true
                    ),
                    to_status = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                    date = table.Column<DateOnly>(type: "date", nullable: true),
                    loss_reason = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: true
                    ),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_event_log", x => x.id);
                    table.ForeignKey(
                        name: "fk_event_log_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "fk_event_log_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id"
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_event_log_organization_id_entity_type_entity_id_sequence",
                table: "event_log",
                columns: new[] { "organization_id", "entity_type", "entity_id", "sequence" }
            );

            migrationBuilder.CreateIndex(
                name: "ix_event_log_user_id",
                table: "event_log",
                column: "user_id"
            );

            // Salt ekleme, katman c (spec 0007 plan R1): uygulama dışından gelen yazmaya da karşı
            // UPDATE, DELETE ve TRUNCATE reddedilir. Ham SQL yalnız migration'da (TenantFilterBypassTests).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION event_log_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'event_log is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE TRIGGER trg_event_log_reject_update_delete
                    BEFORE UPDATE OR DELETE ON event_log
                    FOR EACH ROW EXECUTE FUNCTION event_log_reject_change();

                CREATE TRIGGER trg_event_log_reject_truncate
                    BEFORE TRUNCATE ON event_log
                    FOR EACH STATEMENT EXECUTE FUNCTION event_log_reject_change();
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_event_log_reject_truncate ON event_log;
                DROP TRIGGER IF EXISTS trg_event_log_reject_update_delete ON event_log;
                DROP FUNCTION IF EXISTS event_log_reject_change();
                """
            );

            migrationBuilder.DropTable(name: "event_log");

            migrationBuilder.DropColumn(name: "closed_date", table: "quotes");

            migrationBuilder.DropColumn(name: "closing_note", table: "quotes");

            migrationBuilder.DropColumn(name: "loss_reason", table: "quotes");

            migrationBuilder.DropColumn(name: "sent_date", table: "quotes");
        }
    }
}
