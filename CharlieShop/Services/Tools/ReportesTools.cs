using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Tools
{
    public class ReportesTools
    {
        private readonly DbConnection _dbConnection;

        public ReportesTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<object?> ConsultarReporteVentasAsync(
            DateTime fechaInicio,
            DateTime fechaFin)
        {
            if (fechaInicio.Date > fechaFin.Date)
                throw new ArgumentException(
                    "La fecha inicial no puede ser posterior a la fecha final."
                );

            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                CALL public.sp_reporte_ventas(
                    @FechaInicio,
                    @FechaFin,
                    NULL
                );
                """;

            return await connection.QueryFirstOrDefaultAsync(
                sql,
                new
                {
                    FechaInicio = fechaInicio.Date,
                    FechaFin = fechaFin.Date
                }
            );
        }

        public async Task<object?> ConsultarReporteClientesAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                CALL public.sp_reporte_clientes(NULL);
                """;

            return await connection.QueryFirstOrDefaultAsync(sql);
        }

        public async Task<object?> ConsultarReporteCuentasPorCobrarAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                CALL public.sp_reporte_cuentas_por_cobrar(NULL);
                """;

            return await connection.QueryFirstOrDefaultAsync(sql);
        }

        public async Task<object?> ConsultarReporteInventarioAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                CALL public.sp_reporte_inventario(NULL);
                """;

            return await connection.QueryFirstOrDefaultAsync(sql);
        }

        public async Task<object?> ConsultarProductosMasVendidosAsync()
        {
            using var connection = _dbConnection.CreateConnection();

            const string sql = """
                CALL public.sp_reporte_productos_mas_vendidos(NULL);
                """;

            return await connection.QueryFirstOrDefaultAsync(sql);
        }
    }
}