using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobTransitions : Migration
    {
        /// <summary>
        /// Kapalı iş varken geri dönüş reddedilir: kapanış bilgisi ve gerekçe sütunlarla birlikte silinirdi (spec 0031;
        /// 0012 review round 1 F-4 deseni).
        /// </summary>
        public const string DownGuardMessage =
            "AddJobTransitions geri alınamaz: kapalı (TAMAMLANDI ya da İPTAL) iş var.";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cancel_reason",
                table: "jobs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                table: "jobs",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<Guid>(
                name: "closed_by",
                table: "jobs",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "closed_on",
                table: "jobs",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "jobs",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u
            );

            migrationBuilder.AddColumn<int>(
                name: "from_job_status",
                table: "event_log",
                type: "integer",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "to_job_status",
                table: "event_log",
                type: "integer",
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_jobs_closed_by",
                table: "jobs",
                column: "closed_by"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_cancel_reason",
                table: "jobs",
                sql: "(status = 'Cancelled') = (cancel_reason IS NOT NULL) AND (cancel_reason IS NULL OR char_length(cancel_reason) BETWEEN 1 AND 500)"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_closure_fields",
                table: "jobs",
                sql: "(status = 'Active') = (closed_on IS NULL AND closed_at IS NULL AND closed_by IS NULL) AND (status = 'Active' OR (closed_on IS NOT NULL AND closed_at IS NOT NULL AND closed_by IS NOT NULL))"
            );

            migrationBuilder.AddForeignKey(
                name: "fk_jobs_users_closed_by",
                table: "jobs",
                column: "closed_by",
                principalTable: "users",
                principalColumn: "id"
            );

            // Plan 0031 R2 (a): kapalı işin satırı yazılamaz. İşin satırı FOR SHARE ile kilitlenir: eşzamanlı bir iş
            // geçişi önce tamamlanırsa satır işlemi yeni durumu görür ve reddedilir (SCJ01); satır işlemi önce
            // tamamlanırsa geçiş onu bekler. İş satırın kurumunda aranır.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION revenue_lines_check_job() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE
                    v_status text;
                BEGIN
                    SELECT j.status INTO v_status
                        FROM jobs j
                        WHERE j.id = NEW.job_id AND j.organization_id = NEW.organization_id
                        FOR SHARE;
                    IF v_status IS DISTINCT FROM 'Active' THEN
                        RAISE EXCEPTION 'revenue_lines: job is closed'
                            USING ERRCODE = 'SCJ01';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER trg_revenue_lines_check_job
                    BEFORE INSERT OR UPDATE ON revenue_lines
                    FOR EACH ROW EXECUTE FUNCTION revenue_lines_check_job();
                """
            );

            // Plan 0031 R2 (b), R3: kapalı iş değişmez (SCJ03); tahsil bekleyen satırı olan iş tamamlanamaz (SCJ02).
            // Satır denetimi işin satır kilidi alındıktan sonra yeni bir anlık görüntüyle çalışır: satır işlemi işin
            // satırını FOR SHARE ile tuttuğundan geçiş onun commit'ini bekler ve sonucunu görür. DELETE serbesttir
            // (kurum silme yolu, ADR-0007).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION jobs_check_transition() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD.status <> 'Active' THEN
                        RAISE EXCEPTION 'jobs: closed job is immutable'
                            USING ERRCODE = 'SCJ03';
                    END IF;
                    IF NEW.status = 'Completed' AND EXISTS (
                        SELECT 1 FROM revenue_lines l
                            WHERE l.job_id = NEW.id AND l.status <> 'Collected'
                    ) THEN
                        RAISE EXCEPTION 'jobs: job has open revenue lines'
                            USING ERRCODE = 'SCJ02';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER trg_jobs_check_transition
                    BEFORE UPDATE ON jobs
                    FOR EACH ROW EXECUTE FUNCTION jobs_check_transition();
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
                    IF EXISTS (SELECT 1 FROM jobs WHERE status <> 'Active') THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.Sql(
                """
                DROP TRIGGER trg_jobs_check_transition ON jobs;
                DROP FUNCTION jobs_check_transition();
                DROP TRIGGER trg_revenue_lines_check_job ON revenue_lines;
                DROP FUNCTION revenue_lines_check_job();
                """
            );

            migrationBuilder.DropForeignKey(name: "fk_jobs_users_closed_by", table: "jobs");

            migrationBuilder.DropIndex(name: "ix_jobs_closed_by", table: "jobs");

            migrationBuilder.DropCheckConstraint(name: "ck_jobs_cancel_reason", table: "jobs");

            migrationBuilder.DropCheckConstraint(name: "ck_jobs_closure_fields", table: "jobs");

            migrationBuilder.DropColumn(name: "cancel_reason", table: "jobs");

            migrationBuilder.DropColumn(name: "closed_at", table: "jobs");

            migrationBuilder.DropColumn(name: "closed_by", table: "jobs");

            migrationBuilder.DropColumn(name: "closed_on", table: "jobs");

            migrationBuilder.DropColumn(name: "xmin", table: "jobs");

            migrationBuilder.DropColumn(name: "from_job_status", table: "event_log");

            migrationBuilder.DropColumn(name: "to_job_status", table: "event_log");
        }
    }
}
