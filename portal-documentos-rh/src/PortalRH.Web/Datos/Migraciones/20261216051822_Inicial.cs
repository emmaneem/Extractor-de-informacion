using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PortalRH.Web.Datos.Migraciones
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "rh");

            migrationBuilder.CreateTable(
                name: "Bitacora",
                schema: "rh",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FechaUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsuarioRHId = table.Column<int>(type: "int", nullable: true),
                    UsuarioRH = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Accion = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    CandidatoId = table.Column<int>(type: "int", nullable: true),
                    Detalle = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Ip = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bitacora", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Candidatos",
                schema: "rh",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NombreCompleto = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    WhatsApp = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: false),
                    Correo = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    Vacante = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    TokenHash = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    EnlaceVenceUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EnlaceActivo = table.Column<bool>(type: "bit", nullable: false),
                    AvisoAceptadoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AvisoVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Nombres = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    ApellidoPaterno = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    ApellidoMaterno = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    Curp = table.Column<string>(type: "char(18)", unicode: false, fixedLength: true, maxLength: 18, nullable: true),
                    Rfc = table.Column<string>(type: "nchar(13)", fixedLength: true, maxLength: 13, nullable: true),
                    Nss = table.Column<string>(type: "char(11)", unicode: false, fixedLength: true, maxLength: 11, nullable: true),
                    DatosCapturadosUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreadoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreadoPorId = table.Column<int>(type: "int", nullable: true),
                    ActualizadoUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Candidatos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UsuariosRH",
                schema: "rh",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Usuario = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    HashContrasena = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    SelloSeguridad = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false),
                    IntentosFallidos = table.Column<int>(type: "int", nullable: false),
                    BloqueadoHastaUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreadoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UltimoAccesoUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsuariosRH", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Documentos",
                schema: "rh",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CandidatoId = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    NombreOriginal = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    TipoContenido = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Extension = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    TamanoBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    ConvertidoDeImagen = table.Column<bool>(type: "bit", nullable: false),
                    Estado = table.Column<int>(type: "int", nullable: false),
                    MotivoRechazo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SubidoUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevisadoUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevisadoPorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Documentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Documentos_Candidatos_CandidatoId",
                        column: x => x.CandidatoId,
                        principalSchema: "rh",
                        principalTable: "Candidatos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocumentosContenido",
                schema: "rh",
                columns: table => new
                {
                    DocumentoId = table.Column<int>(type: "int", nullable: false),
                    Datos = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentosContenido", x => x.DocumentoId);
                    table.ForeignKey(
                        name: "FK_DocumentosContenido_Documentos_DocumentoId",
                        column: x => x.DocumentoId,
                        principalSchema: "rh",
                        principalTable: "Documentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Bitacora_CandidatoId",
                schema: "rh",
                table: "Bitacora",
                column: "CandidatoId");

            migrationBuilder.CreateIndex(
                name: "IX_Bitacora_FechaUtc",
                schema: "rh",
                table: "Bitacora",
                column: "FechaUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Candidatos_Estado",
                schema: "rh",
                table: "Candidatos",
                column: "Estado");

            migrationBuilder.CreateIndex(
                name: "IX_Candidatos_TokenHash",
                schema: "rh",
                table: "Candidatos",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Documentos_CandidatoId_Tipo",
                schema: "rh",
                table: "Documentos",
                columns: new[] { "CandidatoId", "Tipo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UsuariosRH_Usuario",
                schema: "rh",
                table: "UsuariosRH",
                column: "Usuario",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Bitacora",
                schema: "rh");

            migrationBuilder.DropTable(
                name: "DocumentosContenido",
                schema: "rh");

            migrationBuilder.DropTable(
                name: "UsuariosRH",
                schema: "rh");

            migrationBuilder.DropTable(
                name: "Documentos",
                schema: "rh");

            migrationBuilder.DropTable(
                name: "Candidatos",
                schema: "rh");
        }
    }
}
