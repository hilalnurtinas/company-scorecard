using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectJobs : Migration
    {
        /// <summary>
        /// Teklifsiz iş varken geri dönüş reddedilir: <c>quote_id</c> yeniden zorunlu olamaz ve konu sütunla silinir (spec
        /// 0036; 0031/0034 deseni).
        /// </summary>
        public const string DownGuardMessage = "AddDirectJobs geri alınamaz: teklifsiz iş var.";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "quote_id",
                table: "jobs",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid"
            );

            migrationBuilder.AddColumn<string>(
                name: "subject",
                table: "jobs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_jobs_direct_subject",
                table: "jobs",
                sql: "(quote_id IS NULL) = (subject IS NOT NULL) AND (subject IS NULL OR char_length(subject) BETWEEN 1 AND 200)"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM jobs WHERE quote_id IS NULL) THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.DropCheckConstraint(name: "ck_jobs_direct_subject", table: "jobs");

            migrationBuilder.DropColumn(name: "subject", table: "jobs");

            migrationBuilder.AlterColumn<Guid>(
                name: "quote_id",
                table: "jobs",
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
