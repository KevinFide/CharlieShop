
using Dapper;
using CharlieShop.Data;
using System.Data;
using System.Text.RegularExpressions;

namespace CharlieShop.Services
{
    public class DynamicQueryService
    {
        private readonly DbConnection _dbConnection;
        private readonly SqlQueryValidator _sqlValidator;

        private const int LimiteResultados = 100;
        private const int TiempoMaximoSegundos = 15;

        public DynamicQueryService(
            DbConnection dbConnection,
            SqlQueryValidator sqlValidator)
        {
            _dbConnection = dbConnection;
            _sqlValidator = sqlValidator;
        }

        /// <summary>
        /// Ejecuta una consulta SQL validada y devuelve sus resultados.
        /// </summary>
        public async Task<ResultadoConsultaDinamica> EjecutarConsultaAsync(
            string consultaSql)
        {
            try
            {
                // 1. Validar la consulta.
                var validacion = _sqlValidator.Validar(consultaSql);

                if (!validacion.EsValida)
                {
                    return new ResultadoConsultaDinamica
                    {
                        Exito = false,
                        Mensaje = validacion.Mensaje
                    };
                }

                // 2. Aplicar un límite de resultados.
                string consultaLimitada = AplicarLimite(consultaSql);

                // 3. Ejecutar la consulta.
                using var connection = _dbConnection.CreateConnection();

                var comando = new CommandDefinition(
                    commandText: consultaLimitada,
                    commandTimeout: TiempoMaximoSegundos,
                    commandType: CommandType.Text
                );

                var resultados = await connection.QueryAsync(comando);

                // 4. Convertir los resultados a una estructura serializable.
                var filas = resultados
                    .Select(fila =>
                        (IDictionary<string, object>)fila
                    )
                    .Select(fila =>
                        fila.ToDictionary(
                            columna => columna.Key,
                            columna => columna.Value == DBNull.Value
                                ? null
                                : columna.Value
                        )
                    )
                    .ToList();

                return new ResultadoConsultaDinamica
                {
                    Exito = true,
                    Mensaje = filas.Count == 0
                        ? "La consulta no devolvió resultados."
                        : $"Consulta ejecutada correctamente. Se obtuvieron {filas.Count} registros.",
                    CantidadResultados = filas.Count,
                    Resultados = filas
                };
            }
            catch (TimeoutException)
            {
                return new ResultadoConsultaDinamica
                {
                    Exito = false,
                    Mensaje = "La consulta superó el tiempo máximo permitido."
                };
            }
            catch (Exception)
            {
                return new ResultadoConsultaDinamica
                {
                    Exito = false,
                    Mensaje = "Ocurrió un error al ejecutar la consulta."
                };
            }
        }

        /// <summary>
        /// Agrega un límite de resultados para evitar consultas demasiado grandes.
        /// </summary>
        private static string AplicarLimite(string consulta)
        {
            consulta = consulta.Trim().TrimEnd(';');

            // Si ya existe un LIMIT, se respeta el límite más restrictivo.
            var coincidencia = Regex.Match(
                consulta,
                @"\bLIMIT\s+(\d+)\s*$",
                RegexOptions.IgnoreCase
            );

            if (coincidencia.Success)
            {
                if (int.TryParse(coincidencia.Groups[1].Value, out int limite))
                {
                    if (limite > LimiteResultados)
                    {
                        consulta = consulta[..coincidencia.Index]
                            + $"LIMIT {LimiteResultados}";
                    }

                    return consulta;
                }
            }

            return $"{consulta} LIMIT {LimiteResultados}";
        }
    }

    public class ResultadoConsultaDinamica
    {
        public bool Exito { get; set; }

        public string Mensaje { get; set; } = string.Empty;

        public int CantidadResultados { get; set; }

        public List<Dictionary<string, object?>> Resultados { get; set; } = new();
    }
}
