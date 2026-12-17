using Dapper;
using CharlieShop.Data;
using System.Data;
using Microsoft.Extensions.Logging;

namespace CharlieShop.Services
{
    public class DynamicQueryService
    {
        private readonly DbConnection _dbConnection;
        private readonly SqlQueryValidator _sqlValidator;
        private readonly ILogger<DynamicQueryService> _logger;

        private const int LimiteResultados = 100;
        private const int TiempoMaximoSegundos = 15;

        public DynamicQueryService(
            DbConnection dbConnection,
            SqlQueryValidator sqlValidator,
            ILogger<DynamicQueryService> logger)
        {
            _dbConnection = dbConnection;
            _sqlValidator = sqlValidator;
            _logger = logger;
        }

        public async Task<ResultadoConsultaDinamica> EjecutarConsultaAsync(string consultaSql)
        {
            if (string.IsNullOrWhiteSpace(consultaSql))
                return Fallo("La consulta SQL está vacía.");

            var validacion = _sqlValidator.Validar(consultaSql);
            if (!validacion.EsValida)
                return Fallo(validacion.Mensaje);

            try
            {
                string consultaLimitada = AplicarLimite(consultaSql);
                using var connection = _dbConnection.CreateConnection();
                // DbConnection.CreateConnection() expone IDbConnection; abrir de forma compatible.
                connection.Open();

                // Defensa en profundidad: aunque la validación falle, PostgreSQL impide escrituras.
                using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
                await connection.ExecuteAsync(
                    new CommandDefinition("SET TRANSACTION READ ONLY", transaction: transaction,
                        commandTimeout: TiempoMaximoSegundos));
                await connection.ExecuteAsync(
                    new CommandDefinition($"SET LOCAL statement_timeout = '{TiempoMaximoSegundos}s'", transaction: transaction,
                        commandTimeout: TiempoMaximoSegundos));
                await connection.ExecuteAsync(
                    new CommandDefinition("SET LOCAL lock_timeout = '3s'", transaction: transaction,
                        commandTimeout: TiempoMaximoSegundos));

                var filas = await connection.QueryAsync(
                    new CommandDefinition(consultaLimitada, transaction: transaction,
                        commandTimeout: TiempoMaximoSegundos, commandType: CommandType.Text));

                var resultados = filas.Select(fila => (IDictionary<string, object>)fila)
                    .Select(fila => fila.ToDictionary(
                        columna => columna.Key,
                        columna => columna.Value == DBNull.Value ? null : columna.Value))
                    .ToList();

                transaction.Commit();
                return new ResultadoConsultaDinamica
                {
                    Exito = true,
                    Mensaje = resultados.Count == 0
                        ? "La consulta no devolvió resultados."
                        : $"Consulta ejecutada correctamente. Se obtuvieron {resultados.Count} registros.",
                    CantidadResultados = resultados.Count,
                    Resultados = resultados
                };
            }
            catch (Exception ex) when (EsTimeout(ex))
            {
                _logger.LogWarning(ex, "La consulta dinámica superó el tiempo máximo.");
                return Fallo("La consulta superó el tiempo máximo permitido.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al ejecutar consulta dinámica validada.");
                return Fallo("Ocurrió un error al ejecutar la consulta.");
            }
        }

        private static bool EsTimeout(Exception ex) =>
            ex is TimeoutException || ex.GetType().Name.Contains("Timeout", StringComparison.OrdinalIgnoreCase) ||
            ex.InnerException is TimeoutException;

        private static string AplicarLimite(string consulta)
        {
            string limpia = consulta.Trim().TrimEnd(';').Trim();
            // El envoltorio aplica el límite externo incluso si el SELECT ya tiene OFFSET,
            // LIMIT, FETCH u ORDER BY. No se concatena LIMIT al final de la consulta original.
            return $"SELECT * FROM ({limpia}) AS consulta_charlie_limitada LIMIT {LimiteResultados}";
        }

        private static ResultadoConsultaDinamica Fallo(string mensaje) => new()
        {
            Exito = false,
            Mensaje = mensaje
        };
    }

    public class ResultadoConsultaDinamica
    {
        public bool Exito { get; set; }
        public string Mensaje { get; set; } = string.Empty;
        public int CantidadResultados { get; set; }
        public List<Dictionary<string, object?>> Resultados { get; set; } = new();
    }
}
