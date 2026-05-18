using FirebirdSql.Data.FirebirdClient;
using SendFile.Classes.Models;
using System.Data;

namespace SendFile.Classes.Services
{
    public sealed class FirebirdDocumentRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<FirebirdDocumentRepository> _logger;
        private readonly bool _incrementWrongPinCounter;
        private string ConnectionStringTemplate = "User={0};Password={1};Database={2};DataSource={3};Port={4};Dialect={5};Charset={6}";

        public FirebirdDocumentRepository(
            IConfiguration configuration,
            ILogger<FirebirdDocumentRepository> logger)
        {

            _connectionString = string.Format(ConnectionStringTemplate, configuration["DBConfiguration:UserName"], configuration["DBConfiguration:Password"],
                                    configuration["DBConfiguration:DBPath"], configuration["DBConfiguration:ServerName"], configuration["DBConfiguration:Port"],
                                    configuration["DBConfiguration:Dialect"], configuration["DBConfiguration:CodePage"]);

            _logger = logger;
            _incrementWrongPinCounter = configuration.GetValue<bool>("Gateway:IncrementWrongPinCounter");
        }

        public async Task<DocumentFileResult?> GetDocumentAsync(
            string documentId,
            string documentPinCode,
            CancellationToken cancellationToken = default)
        {
            await using var connection = new FbConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            var sql = @"SELECT ID, FILENAME, DATA FROM DOCUMENTS WHERE DOCUMENTID = @documentId AND PINCODE = @documentPinCode ROWS 1";

            await using var command = new FbCommand(sql, connection);
            command.Parameters.Add("@documentId", FbDbType.VarChar).Value = documentId;
            command.Parameters.Add("@documentPinCode", FbDbType.VarChar).Value = documentPinCode;    
    
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);

            if (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetInt32(0);
                var fileName = reader.IsDBNull(1) ? "document.png" : reader.GetString(1);
                var content = await ReadBlobAsync(reader, 2, cancellationToken);

                return new DocumentFileResult
                {
                    Id = id,
                    FileName = fileName,
                    Content = content,
                    ContentType = GuessContentType(fileName)
                };
            }  
  
            if (_incrementWrongPinCounter)
            {
                await IncrementWrongPinCounterIfDocumentExistsAsync(connection, documentId, cancellationToken);
            }

            return null;
        }
                
        private async Task IncrementWrongPinCounterIfDocumentExistsAsync(
            FbConnection connection,
            string documentId,
            CancellationToken cancellationToken)
        {
            const string existsSql = @" SELECT ID FROM DOCUMENTS WHERE DOCUMENTID = @documentId ROWS 1";
    
            await using var existsCommand = new FbCommand(existsSql, connection);
            existsCommand.Parameters.Add("@documentId", FbDbType.VarChar).Value = documentId;   
   
            var exists = await existsCommand.ExecuteScalarAsync(cancellationToken);
            if (exists is null || exists == DBNull.Value)
                return;

            const string updateSql = @" UPDATE DOCUMENTS SET PINCODEENTERCOUNT = COALESCE(PINCODEENTERCOUNT, 0) + 1 WHERE DOCUMENTID = @documentId";
 
            await using var updateCommand = new FbCommand(updateSql, connection);
            updateCommand.Parameters.Add("@documentId", FbDbType.VarChar).Value = documentId;

            var affected = await updateCommand.ExecuteNonQueryAsync(cancellationToken);

            _logger.LogWarning(
                "Wrong pin entered for documentId={DocumentId}. PINCODEENTERCOUNT incremented. Affected={Affected}",
                documentId,
                affected);
        }

        private static async Task<byte[]> ReadBlobAsync(
            FbDataReader reader,
            int ordinal,
            CancellationToken cancellationToken)
        {
            const int bufferSize = 1024920;
            var buffer = new byte[bufferSize];
            long offset = 0;

            await using var ms = new MemoryStream();

            while (true)
            {
                var bytesRead = reader.GetBytes(ordinal, offset, buffer, 0, buffer.Length);
                if (bytesRead <= 0)
                    break;

                await ms.WriteAsync(buffer.AsMemory(0, (int)bytesRead), cancellationToken);
                offset += bytesRead;
            }

            return ms.ToArray();
        }

        private static string GuessContentType(string fileName)
        {
            var ext = Path.GetExtension(fileName).ToLowerInvariant();

            return ext switch
            {
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xls" => "application/vnd.ms-excel",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ".rtf" => "application/rtf",
                ".txt" => "text/plain",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".zip" => "application/zip",
                _ => "application/octet-stream"
            };
        }
    }
}
