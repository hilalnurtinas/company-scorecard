using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerDecisions : Migration
    {
        /// <summary>Müşteri kararı olayı varken geri dönüş reddedilir: olay kaydı salt eklemedir (spec 0030).</summary>
        public const string DownGuardMessage =
            "AddCustomerDecisions geri alınamaz: müşteri kararı olayı var (olay kaydı salt eklemedir).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "user_id",
                table: "event_log",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid"
            );

            migrationBuilder.CreateTable(
                name: "customer_decisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_no = table.Column<int>(type: "integer", nullable: false),
                    share_link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(
                        type: "character varying(16)",
                        maxLength: 16,
                        nullable: false
                    ),
                    name = table.Column<string>(
                        type: "character varying(100)",
                        maxLength: 100,
                        nullable: false
                    ),
                    reason = table.Column<string>(
                        type: "character varying(500)",
                        maxLength: 500,
                        nullable: true
                    ),
                    decided_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_decisions", x => x.id);
                    table.CheckConstraint(
                        "ck_customer_decisions_name_length",
                        "char_length(name) BETWEEN 1 AND 100"
                    );
                    table.CheckConstraint(
                        "ck_customer_decisions_reason_only_on_reject",
                        "reason IS NULL OR kind = 'Rejected'"
                    );
                    table.ForeignKey(
                        name: "fk_customer_decisions_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "fk_customer_decisions_quote_share_links_share_link_id",
                        column: x => x.share_link_id,
                        principalTable: "quote_share_links",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_customer_decisions_quotes_quote_id",
                        column: x => x.quote_id,
                        principalTable: "quotes",
                        principalColumn: "id"
                    );
                }
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_event_log_user_unless_customer_decision",
                table: "event_log",
                sql: "(user_id IS NULL) = (entity_type = 'customer_decision')"
            );

            migrationBuilder.CreateIndex(
                name: "ix_customer_decisions_one_per_revision",
                table: "customer_decisions",
                columns: new[] { "quote_id", "revision_no" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_customer_decisions_organization_id",
                table: "customer_decisions",
                column: "organization_id"
            );

            migrationBuilder.CreateIndex(
                name: "ix_customer_decisions_share_link_id",
                table: "customer_decisions",
                column: "share_link_id"
            );

            // Spec 0030 (invariant 3, ADR-0007): salt ekleme. UPDATE ve TRUNCATE her zaman, DELETE yalnız kurum silme
            // kapısı (purge_organization) açıkken ve yalnız silinen kurumun satırında geçer.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION customer_decisions_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE'
                        AND OLD.organization_id::text = current_setting('scorecard.purge_org', true) THEN
                        RETURN OLD;
                    END IF;
                    RAISE EXCEPTION 'customer_decisions is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001';
                END;
                $$;

                CREATE TRIGGER trg_customer_decisions_reject_update_delete
                    BEFORE UPDATE OR DELETE ON customer_decisions
                    FOR EACH ROW EXECUTE FUNCTION customer_decisions_reject_change();

                CREATE TRIGGER trg_customer_decisions_reject_truncate
                    BEFORE TRUNCATE ON customer_decisions
                    FOR EACH STATEMENT EXECUTE FUNCTION customer_decisions_reject_change();
                """
            );

            // Plan 0030 R2: karar, teklif GÖNDERİLDİ ve kararın sürümü geçerli sürümken yazılır. Teklif satırı FOR SHARE
            // ile kilitlenir: eşzamanlı bir durum geçişi önce tamamlanırsa karar yeni durumu görür ve reddedilir; karar
            // önce tamamlanırsa geçiş onu bekler (önce tamamlanan geçerlidir). Teklif kararın kurumunda aranır.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION customer_decisions_check_quote() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE
                    v_status text;
                    v_revision integer;
                BEGIN
                    SELECT q.status, q.current_revision_no INTO v_status, v_revision
                        FROM quotes q
                        WHERE q.id = NEW.quote_id AND q.organization_id = NEW.organization_id
                        FOR SHARE;
                    IF v_status IS DISTINCT FROM 'Sent' OR v_revision IS DISTINCT FROM NEW.revision_no THEN
                        RAISE EXCEPTION 'customer_decisions: quote is not open at this revision'
                            USING ERRCODE = 'SCQ01';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER trg_customer_decisions_check_quote
                    BEFORE INSERT ON customer_decisions
                    FOR EACH ROW EXECUTE FUNCTION customer_decisions_check_quote();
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
                    IF EXISTS (SELECT 1 FROM event_log WHERE entity_type = 'customer_decision') THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.DropTable(name: "customer_decisions");

            migrationBuilder.Sql(
                """
                DROP FUNCTION customer_decisions_reject_change();
                DROP FUNCTION customer_decisions_check_quote();
                """
            );

            // Geri dönüş yalnız müşteri kararı olayı yokken mümkündür (yukarıdaki koruma).

            migrationBuilder.DropCheckConstraint(
                name: "ck_event_log_user_unless_customer_decision",
                table: "event_log"
            );

            migrationBuilder.AlterColumn<Guid>(
                name: "user_id",
                table: "event_log",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true
            );
        }
    }
}
