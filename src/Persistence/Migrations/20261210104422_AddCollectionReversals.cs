using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <summary>
    /// Spec 0013: tahsilatı geri alma kayıtları (<c>collection_reversals</c>). Salt eklemedir: UPDATE ve
    /// TRUNCATE'i tetikleyici reddeder. DELETE bilinçli olarak reddedilmez (plan R3): BEFORE DELETE satır
    /// tetikleyicisi kurum silmedeki FK CASCADE silmesini de engellerdi (Known traps, B-19); uygulamada silme
    /// yolu yoktur ve <c>AppendOnlyGuard</c> silmeyi reddeder. <c>event_log</c> değişmez (yeni olay türü
    /// yalnız enum değeridir).
    /// </summary>
    public partial class AddCollectionReversals : Migration
    {
        /// <summary>
        /// Geri alma koşulu (0012 review round 1 F-4 deseni): geri alma kaydı ya da geri alma olayı varken
        /// tablo düşürülürse olayın bağlı olduğu gerekçe kaybolur. Down açık mesajla, hiçbir şeyi
        /// değiştirmeden düşer.
        /// </summary>
        public const string DownGuardMessage =
            "AddCollectionReversals geri alınamaz: tahsilat geri alma kaydı ya da geri alma olayı var (salt ekleme).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "collection_reversals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revenue_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(
                        type: "character varying(500)",
                        maxLength: 500,
                        nullable: false
                    ),
                    collected_note = table.Column<string>(
                        type: "character varying(500)",
                        maxLength: 500,
                        nullable: true
                    ),
                    amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: false
                    ),
                    collected_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reversed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reversed_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_collection_reversals", x => x.id);
                    table.CheckConstraint("ck_collection_reversals_amount_positive", "amount > 0");
                    table.ForeignKey(
                        name: "fk_collection_reversals_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "fk_collection_reversals_revenue_lines_revenue_line_id",
                        column: x => x.revenue_line_id,
                        principalTable: "revenue_lines",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_collection_reversals_users_reversed_by",
                        column: x => x.reversed_by,
                        principalTable: "users",
                        principalColumn: "id"
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_collection_reversals_organization_id",
                table: "collection_reversals",
                column: "organization_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_collection_reversals_revenue_line_id",
                table: "collection_reversals",
                column: "revenue_line_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_collection_reversals_reversed_by",
                table: "collection_reversals",
                column: "reversed_by"
            );

            // Salt ekleme, veritabanı katmanı (plan R3): UPDATE ve TRUNCATE reddedilir; DELETE değil.
            // Ham SQL yalnız migration'da (TenantFilterBypassTests).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION collection_reversals_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'collection_reversals is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE TRIGGER trg_collection_reversals_reject_update
                    BEFORE UPDATE ON collection_reversals
                    FOR EACH ROW EXECUTE FUNCTION collection_reversals_reject_change();

                CREATE TRIGGER trg_collection_reversals_reject_truncate
                    BEFORE TRUNCATE ON collection_reversals
                    FOR EACH STATEMENT EXECUTE FUNCTION collection_reversals_reject_change();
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
                    IF EXISTS (SELECT 1 FROM collection_reversals)
                        OR EXISTS (SELECT 1 FROM event_log WHERE type = 'CollectionReversed') THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_collection_reversals_reject_truncate ON collection_reversals;
                DROP TRIGGER IF EXISTS trg_collection_reversals_reject_update ON collection_reversals;
                DROP FUNCTION IF EXISTS collection_reversals_reject_change();
                """
            );

            migrationBuilder.DropTable(name: "collection_reversals");
        }
    }
}
