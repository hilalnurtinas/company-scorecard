using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOpenEndedJobs : Migration
    {
        /// <summary>
        /// Süresiz iş varken geri dönüş reddedilir: aylık bedel sütunla birlikte silinir ve önceki sürüm şablonu tanımaz
        /// (spec 0033; 0031 deseni).
        /// </summary>
        public const string DownGuardMessage =
            "AddOpenEndedJobs geri alınamaz: süresiz aylık tekrarlı iş var.";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "monthly_amount",
                table: "jobs",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_jobs_organization_id_open_ended_active",
                table: "jobs",
                column: "organization_id",
                filter: "template = 'RecurringOpenEnded' AND status = 'Active'"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_monthly_amount",
                table: "jobs",
                sql: "(template = 'RecurringOpenEnded') = (monthly_amount IS NOT NULL) AND (monthly_amount IS NULL OR monthly_amount > 0)"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM jobs WHERE template = 'RecurringOpenEnded') THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.DropIndex(
                name: "ix_jobs_organization_id_open_ended_active",
                table: "jobs"
            );

            migrationBuilder.DropCheckConstraint(name: "ck_jobs_monthly_amount", table: "jobs");

            migrationBuilder.DropColumn(name: "monthly_amount", table: "jobs");
        }
    }
}
