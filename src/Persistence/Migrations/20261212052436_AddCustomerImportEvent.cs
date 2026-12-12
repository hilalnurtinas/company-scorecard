using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <summary>
    /// Spec 0021: aktarım olayının sayı alanı (<c>event_log.item_count</c>). Olay kaydı salt eklemedir; aktarım
    /// olayı varken geri alma veri kaybettireceği için reddedilir.
    /// </summary>
    public partial class AddCustomerImportEvent : Migration
    {
        public const string DownGuardMessage =
            "AddCustomerImportEvent geri alınamaz: müşteri aktarım olayı var (spec 0021).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "item_count",
                table: "event_log",
                type: "integer",
                nullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM event_log WHERE entity_type = 'customer_import') THEN
                        RAISE EXCEPTION '{DownGuardMessage}';
                    END IF;
                END $$;
                """
            );

            migrationBuilder.DropColumn(name: "item_count", table: "event_log");
        }
    }
}
