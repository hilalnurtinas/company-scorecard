using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <summary>
    /// Spec 0015: hedefler (<c>targets</c>) ve salt ekleme hedef tarihçesi (<c>target_changes</c>);
    /// <c>event_log</c>'a hedef olayı için iki boş olabilir sütun (<c>previous_amount</c>, <c>target_scope</c>
    /// tam sayı) — yalnız ALTER, satır güncellenmez, tetikleyici aynen kalır (plan R4). Tarihçede UPDATE ve
    /// TRUNCATE'i tetikleyici reddeder; DELETE bilinçli olarak reddedilmez (plan R3; Known traps, B-19).
    /// </summary>
    public partial class AddTargets : Migration
    {
        /// <summary>
        /// Geri alma koşulu (0012 review round 1 F-4 deseni): hedef tarihçesi ya da hedef olayı varken tablolar
        /// ve sütunlar düşürülürse salt ekleme kaydı kaybolur. Down açık mesajla, hiçbir şeyi değiştirmeden düşer.
        /// </summary>
        public const string DownGuardMessage =
            "AddTargets geri alınamaz: hedef tarihçesi ya da hedef değişti olayı var (salt ekleme).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "previous_amount",
                table: "event_log",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "target_scope",
                table: "event_log",
                type: "integer",
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "targets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    scope = table.Column<string>(
                        type: "character varying(16)",
                        maxLength: 16,
                        nullable: false
                    ),
                    index = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: true
                    ),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_targets", x => x.id);
                    table.CheckConstraint(
                        "ck_targets_amount_whole_positive",
                        "amount IS NULL OR (amount = trunc(amount) AND amount > 0)"
                    );
                    table.CheckConstraint(
                        "ck_targets_index_range",
                        "(scope = 'Month' AND \"index\" BETWEEN 1 AND 12) OR (scope = 'Quarter' AND \"index\" BETWEEN 1 AND 4)"
                    );
                    table.ForeignKey(
                        name: "fk_targets_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "target_changes",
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
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: true
                    ),
                    amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: true
                    ),
                    past_month_correction = table.Column<bool>(type: "boolean", nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_target_changes", x => x.id);
                    table.CheckConstraint(
                        "ck_target_changes_amounts",
                        "(previous_amount IS NOT NULL OR amount IS NOT NULL) AND (previous_amount IS NULL OR (previous_amount = trunc(previous_amount) AND previous_amount > 0)) AND (amount IS NULL OR (amount = trunc(amount) AND amount > 0))"
                    );
                    table.ForeignKey(
                        name: "fk_target_changes_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "fk_target_changes_targets_target_id",
                        column: x => x.target_id,
                        principalTable: "targets",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_target_changes_users_changed_by",
                        column: x => x.changed_by,
                        principalTable: "users",
                        principalColumn: "id"
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_target_changes_changed_by",
                table: "target_changes",
                column: "changed_by"
            );

            migrationBuilder.CreateIndex(
                name: "ix_target_changes_organization_id",
                table: "target_changes",
                column: "organization_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_target_changes_target_id_sequence",
                table: "target_changes",
                columns: new[] { "target_id", "sequence" }
            );

            migrationBuilder.CreateIndex(
                name: "ux_targets_organization_id_year_scope_index",
                table: "targets",
                columns: new[] { "organization_id", "year", "scope", "index" },
                unique: true
            );

            // Salt ekleme, veritabanı katmanı (plan R3): UPDATE ve TRUNCATE reddedilir; DELETE değil.
            // Ham SQL yalnız migration'da (TenantFilterBypassTests).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION target_changes_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'target_changes is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE TRIGGER trg_target_changes_reject_update
                    BEFORE UPDATE ON target_changes
                    FOR EACH ROW EXECUTE FUNCTION target_changes_reject_change();

                CREATE TRIGGER trg_target_changes_reject_truncate
                    BEFORE TRUNCATE ON target_changes
                    FOR EACH STATEMENT EXECUTE FUNCTION target_changes_reject_change();
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM target_changes)
                        OR EXISTS (SELECT 1 FROM event_log WHERE type = 'TargetChanged') THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_target_changes_reject_truncate ON target_changes;
                DROP TRIGGER IF EXISTS trg_target_changes_reject_update ON target_changes;
                DROP FUNCTION IF EXISTS target_changes_reject_change();
                """
            );

            migrationBuilder.DropTable(name: "target_changes");

            migrationBuilder.DropTable(name: "targets");

            migrationBuilder.DropColumn(name: "previous_amount", table: "event_log");

            migrationBuilder.DropColumn(name: "target_scope", table: "event_log");
        }
    }
}
