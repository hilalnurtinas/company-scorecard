using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCollections : Migration
    {
        /// <summary>
        /// İş numarasının SQL katlaması: numara alfabesi sabittir (<c>İ</c>, <c>Ş</c>, <c>-</c>, rakam) ve
        /// sonuç <c>CustomerText.Fold</c> ile aynıdır (<c>İŞ-001</c> → <c>is-001</c>; testle doğrulanır).
        /// </summary>
        public const string JobSearchKeySql = "lower(translate(number, 'İŞ', 'is'))";

        /// <summary>
        /// Geri alma koşulu (review round 1 F-4): tahsilat ya da satır olayı varken geri alma anlamsızdır —
        /// tahsil edilmiş satırın alanları silinir, olay kaydı salt eklemedir (satır olayları silinemez,
        /// <c>to_status</c> doldurulamaz). Down açık mesajla, hiçbir şeyi değiştirmeden düşer.
        /// </summary>
        public const string DownGuardMessage =
            "AddCollections geri alınamaz: tahsil edilmiş gelir planı satırı ya da satır olayı var (olay kaydı salt eklemedir).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "collected_at",
                table: "revenue_lines",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<Guid>(
                name: "collected_by",
                table: "revenue_lines",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "collected_date",
                table: "revenue_lines",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "collected_note",
                table: "revenue_lines",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true
            );

            // Oluşma sırası (plan, 1b): mevcut satırlar dönem, kimlik sırasıyla numaralanır; sonra kimlik
            // sütunu olur ve sayaç en büyük değerden devam eder. xmin sistem sütunudur, eklenmez.
            migrationBuilder.Sql(
                """
                ALTER TABLE revenue_lines ADD COLUMN sequence bigint;
                UPDATE revenue_lines AS l SET sequence = o.n
                FROM (SELECT id, row_number() OVER (ORDER BY period, id) AS n FROM revenue_lines) AS o
                WHERE l.id = o.id;
                ALTER TABLE revenue_lines ALTER COLUMN sequence SET NOT NULL;
                ALTER TABLE revenue_lines ALTER COLUMN sequence ADD GENERATED ALWAYS AS IDENTITY;
                SELECT setval(
                    pg_get_serial_sequence('revenue_lines', 'sequence'),
                    COALESCE((SELECT max(sequence) FROM revenue_lines), 0) + 1,
                    false
                );
                """
            );

            // Katlanmış iş numarası (plan R6): mevcut işler numaralarından doldurulur.
            migrationBuilder.AddColumn<string>(
                name: "search_key",
                table: "jobs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: ""
            );
            migrationBuilder.Sql($"UPDATE jobs SET search_key = {JobSearchKeySql};");
            migrationBuilder.Sql("ALTER TABLE jobs ALTER COLUMN search_key DROP DEFAULT;");

            // Olay kaydı (plan R4): yalnız ALTER — satır güncellenmez; UPDATE/DELETE/TRUNCATE tetikleyicisi
            // ve EF koruyucusu aynen kalır. Teklif olayında to_status dolu kalır (CHECK, aşağıda).
            migrationBuilder.Sql("ALTER TABLE event_log ALTER COLUMN to_status DROP NOT NULL;");

            migrationBuilder.AddColumn<decimal>(
                name: "amount",
                table: "event_log",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true
            );

            migrationBuilder.AddColumn<bool>(
                name: "past_month_correction",
                table: "event_log",
                type: "boolean",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "period",
                table: "event_log",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<Guid>(
                name: "related_entity_id",
                table: "event_log",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<decimal>(
                name: "remaining_amount",
                table: "event_log",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_revenue_lines_collected_by",
                table: "revenue_lines",
                column: "collected_by"
            );

            migrationBuilder.CreateIndex(
                name: "ix_revenue_lines_organization_id_status_period",
                table: "revenue_lines",
                columns: new[] { "organization_id", "status", "period" }
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_revenue_lines_collected_fields",
                table: "revenue_lines",
                sql: "(status = 'Collected') = (collected_date IS NOT NULL AND collected_by IS NOT NULL AND collected_at IS NOT NULL)"
            );

            migrationBuilder.CreateIndex(
                name: "ix_event_log_related_entity_id",
                table: "event_log",
                column: "related_entity_id"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_event_log_quote_to_status",
                table: "event_log",
                sql: "entity_type <> 'quote' OR to_status IS NOT NULL"
            );

            migrationBuilder.AddForeignKey(
                name: "fk_revenue_lines_users_collected_by",
                table: "revenue_lines",
                column: "collected_by",
                principalTable: "users",
                principalColumn: "id"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM revenue_lines WHERE status = 'Collected')
                        OR EXISTS (SELECT 1 FROM event_log WHERE entity_type = 'revenue_line') THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.DropForeignKey(
                name: "fk_revenue_lines_users_collected_by",
                table: "revenue_lines"
            );

            migrationBuilder.DropIndex(
                name: "ix_revenue_lines_collected_by",
                table: "revenue_lines"
            );

            migrationBuilder.DropIndex(
                name: "ix_revenue_lines_organization_id_status_period",
                table: "revenue_lines"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_revenue_lines_collected_fields",
                table: "revenue_lines"
            );

            migrationBuilder.DropIndex(name: "ix_event_log_related_entity_id", table: "event_log");

            migrationBuilder.DropCheckConstraint(
                name: "ck_event_log_quote_to_status",
                table: "event_log"
            );

            migrationBuilder.DropColumn(name: "collected_at", table: "revenue_lines");

            migrationBuilder.DropColumn(name: "collected_by", table: "revenue_lines");

            migrationBuilder.DropColumn(name: "collected_date", table: "revenue_lines");

            migrationBuilder.DropColumn(name: "collected_note", table: "revenue_lines");

            migrationBuilder.DropColumn(name: "sequence", table: "revenue_lines");

            migrationBuilder.DropColumn(name: "search_key", table: "jobs");

            migrationBuilder.DropColumn(name: "amount", table: "event_log");

            migrationBuilder.DropColumn(name: "past_month_correction", table: "event_log");

            migrationBuilder.DropColumn(name: "period", table: "event_log");

            migrationBuilder.DropColumn(name: "related_entity_id", table: "event_log");

            migrationBuilder.DropColumn(name: "remaining_amount", table: "event_log");

            migrationBuilder.AlterColumn<string>(
                name: "to_status",
                table: "event_log",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true
            );
        }
    }
}
