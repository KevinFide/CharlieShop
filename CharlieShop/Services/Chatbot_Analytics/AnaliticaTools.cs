using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CharlieShop.Data;
using Dapper;

namespace CharlieShop.Services.Chatbot_Analytics
{
    /// <summary>
    /// Ejecuta exclusivamente consultas registradas en AnaliticaQueryCatalog.
    /// </summary>
    public sealed class AnaliticaTools
    {
        private readonly DbConnection _dbConnection;

        public AnaliticaTools(DbConnection dbConnection)
        {
            _dbConnection = dbConnection;
        }

        public async Task<List<Dictionary<string, object?>>> EjecutarAsync(
            string claveConsulta,
            DateTime? fechaInicio = null,
            DateTime? fechaFin = null,
            int limite = 10)
        {
            string sql = AnaliticaQueryCatalog.Obtener(claveConsulta);

            limite = Math.Clamp(limite, 1, 100);

            // Fecha final exclusiva para incluir todo el día indicado.
            DateTime? fechaFinExclusive = fechaFin?.Date.AddDays(1);

            using var connection = _dbConnection.CreateConnection();

            var parametros = new
            {
                FechaInicio = fechaInicio?.Date,
                FechaFinExclusive = fechaFinExclusive,
                Limite = limite
            };

            var filas = await connection.QueryAsync(
                sql,
                parametros,
                commandTimeout: 15);

            return filas
                .Select(fila => (IDictionary<string, object>)fila)
                .Select(fila => fila.ToDictionary(
                    par => par.Key,
                    par => par.Value == DBNull.Value ? null : par.Value))
                .ToList();
        }
    }
}
