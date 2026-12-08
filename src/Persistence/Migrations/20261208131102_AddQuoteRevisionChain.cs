using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQuoteRevisionChain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "current_revision_no",
                table: "quotes",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "sent_date",
                table: "quote_revisions",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "revision_no",
                table: "event_log",
                type: "integer",
                nullable: true
            );

            // Geri doldurma (spec 0008 plan R3): 0007'de gönderilmiş ya da gönderildikten sonra kapanmış
            // tekliflerin R0'ı teklifin gönderim tarihiyle donar; geçerli sürüm R0'dır (sütun varsayılanı).
            // Ham SQL yalnız migration'da (TenantFilterBypassTests).
            migrationBuilder.Sql(
                """
                UPDATE quote_revisions AS r
                SET sent_date = q.sent_date
                FROM quotes AS q
                WHERE r.quote_id = q.id
                    AND r.revision_no = 0
                    AND q.sent_date IS NOT NULL;
                """
            );

            // Salt ekleme, katman c (spec 0008 plan R1): geri doldurmadan SONRA kurulur. Gönderilmiş
            // sürümün (OLD.sent_date dolu) UPDATE'i, her DELETE ve TRUNCATE reddedilir; taslak sürümün
            // düzenlenmesi ve gönderilmesi geçer.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION quote_revisions_reject_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD.sent_date IS NULL THEN
                            RETURN NEW;
                        END IF;
                    END IF;
                    RAISE EXCEPTION 'quote_revisions is append-only: % rejected', TG_OP
                        USING ERRCODE = 'P0001', TABLE = TG_TABLE_NAME;
                END;
                $$;

                CREATE TRIGGER trg_quote_revisions_reject_update_delete
                    BEFORE UPDATE OR DELETE ON quote_revisions
                    FOR EACH ROW EXECUTE FUNCTION quote_revisions_reject_change();

                CREATE TRIGGER trg_quote_revisions_reject_truncate
                    BEFORE TRUNCATE ON quote_revisions
                    FOR EACH STATEMENT EXECUTE FUNCTION quote_revisions_reject_change();
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_quote_revisions_reject_truncate ON quote_revisions;
                DROP TRIGGER IF EXISTS trg_quote_revisions_reject_update_delete ON quote_revisions;
                DROP FUNCTION IF EXISTS quote_revisions_reject_change();
                """
            );

            migrationBuilder.DropColumn(name: "current_revision_no", table: "quotes");

            migrationBuilder.DropColumn(name: "sent_date", table: "quote_revisions");

            migrationBuilder.DropColumn(name: "revision_no", table: "event_log");
        }
    }
}
