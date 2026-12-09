using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyScorecard.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "allocation_template",
                table: "event_log",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true
            );

            migrationBuilder.AddColumn<int>(
                name: "installments",
                table: "event_log",
                type: "integer",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "job_number",
                table: "event_log",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "job_counters",
                columns: table => new
                {
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last = table.Column<int>(type: "integer", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job_counters", x => x.organization_id);
                    table.ForeignKey(
                        name: "fk_job_counters_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(
                        type: "character varying(20)",
                        maxLength: 20,
                        nullable: false
                    ),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: false
                    ),
                    won_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                    template = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                    installments = table.Column<int>(type: "integer", nullable: false),
                    start_period = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jobs", x => x.id);
                    table.CheckConstraint(
                        "ck_jobs_contract_amount_positive",
                        "contract_amount > 0"
                    );
                    table.CheckConstraint("ck_jobs_installments_positive", "installments > 0");
                    table.ForeignKey(
                        name: "fk_jobs_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id"
                    );
                    table.ForeignKey(
                        name: "fk_jobs_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "fk_jobs_quotes_quote_id",
                        column: x => x.quote_id,
                        principalTable: "quotes",
                        principalColumn: "id"
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "revenue_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(
                        type: "numeric(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: false
                    ),
                    status = table.Column<string>(
                        type: "character varying(32)",
                        maxLength: 32,
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revenue_lines", x => x.id);
                    table.CheckConstraint("ck_revenue_lines_amount_positive", "amount > 0");
                    table.ForeignKey(
                        name: "fk_revenue_lines_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "fk_revenue_lines_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "ix_jobs_customer_id",
                table: "jobs",
                column: "customer_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_jobs_organization_id_sequence",
                table: "jobs",
                columns: new[] { "organization_id", "sequence" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "ux_jobs_quote_id",
                table: "jobs",
                column: "quote_id",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "ix_revenue_lines_job_id_period",
                table: "revenue_lines",
                columns: new[] { "job_id", "period" }
            );

            migrationBuilder.CreateIndex(
                name: "ix_revenue_lines_organization_id_period",
                table: "revenue_lines",
                columns: new[] { "organization_id", "period" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "job_counters");

            migrationBuilder.DropTable(name: "revenue_lines");

            migrationBuilder.DropTable(name: "jobs");

            migrationBuilder.DropColumn(name: "allocation_template", table: "event_log");

            migrationBuilder.DropColumn(name: "installments", table: "event_log");

            migrationBuilder.DropColumn(name: "job_number", table: "event_log");
        }
    }
}
