using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobEnding : Migration
    {
        /// <summary>
        /// Sonlandırılmış iş varken geri dönüş reddedilir: son ay, gün ve sonlandıran sütunlarla silinir, önceki sürüm
        /// sonlandırılmış işi uzatırdı (spec 0034 plan R4; 0031/0033 deseni).
        /// </summary>
        public const string DownGuardMessage =
            "AddJobEnding geri alınamaz: sonlandırılmış süresiz iş var.";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_jobs_organization_id_open_ended_active",
                table: "jobs"
            );

            migrationBuilder.AddColumn<Guid>(
                name: "ended_by",
                table: "jobs",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "ended_on",
                table: "jobs",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "ended_period",
                table: "jobs",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "end_period",
                table: "event_log",
                type: "date",
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_jobs_ended_by",
                table: "jobs",
                column: "ended_by"
            );

            migrationBuilder.CreateIndex(
                name: "ix_jobs_organization_id_open_ended_active",
                table: "jobs",
                column: "organization_id",
                filter: "template = 'RecurringOpenEnded' AND status = 'Active' AND ended_period IS NULL"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_ended_fields",
                table: "jobs",
                sql: "(ended_period IS NULL) = (ended_on IS NULL) AND (ended_period IS NULL) = (ended_by IS NULL) AND (ended_period IS NULL OR (template = 'RecurringOpenEnded' AND ended_period >= start_period))"
            );

            migrationBuilder.AddForeignKey(
                name: "fk_jobs_users_ended_by",
                table: "jobs",
                column: "ended_by",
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
                    IF EXISTS (SELECT 1 FROM jobs WHERE ended_period IS NOT NULL) THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.DropForeignKey(name: "fk_jobs_users_ended_by", table: "jobs");

            migrationBuilder.DropIndex(name: "ix_jobs_ended_by", table: "jobs");

            migrationBuilder.DropIndex(
                name: "ix_jobs_organization_id_open_ended_active",
                table: "jobs"
            );

            migrationBuilder.DropCheckConstraint(name: "ck_jobs_ended_fields", table: "jobs");

            migrationBuilder.DropColumn(name: "ended_by", table: "jobs");

            migrationBuilder.DropColumn(name: "ended_on", table: "jobs");

            migrationBuilder.DropColumn(name: "ended_period", table: "jobs");

            migrationBuilder.DropColumn(name: "end_period", table: "event_log");

            migrationBuilder.CreateIndex(
                name: "ix_jobs_organization_id_open_ended_active",
                table: "jobs",
                column: "organization_id",
                filter: "template = 'RecurringOpenEnded' AND status = 'Active'"
            );
        }
    }
}
