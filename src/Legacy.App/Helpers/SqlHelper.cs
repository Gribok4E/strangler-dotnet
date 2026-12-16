using System.Data;
using Microsoft.Data.SqlClient;

namespace Legacy.App.Helpers;

/// <summary>Shared static data access of the legacy application. Every controller calls it directly.</summary>
public static class SqlHelper
{
    public static string ConnectionString;

    public static DataSet ExecuteDataSet(string commandText, CommandType commandType, params SqlParameter[] parameters)
    {
        using (var connection = new SqlConnection(ConnectionString))
        using (var command = new SqlCommand(commandText, connection))
        using (var adapter = new SqlDataAdapter(command))
        {
            command.CommandType = commandType;
            command.Parameters.AddRange(parameters);
            var dataSet = new DataSet();
            adapter.Fill(dataSet);
            return dataSet;
        }
    }

    public static DataTable ExecuteDataTable(string commandText, CommandType commandType, params SqlParameter[] parameters)
    {
        return ExecuteDataSet(commandText, commandType, parameters).Tables[0];
    }

    public static object ExecuteScalar(string commandText, CommandType commandType, params SqlParameter[] parameters)
    {
        using (var connection = new SqlConnection(ConnectionString))
        using (var command = new SqlCommand(commandText, connection))
        {
            command.CommandType = commandType;
            command.Parameters.AddRange(parameters);
            connection.Open();
            return command.ExecuteScalar();
        }
    }

    public static int ExecuteNonQuery(SqlConnection connection, SqlTransaction transaction, string commandText, CommandType commandType, params SqlParameter[] parameters)
    {
        using (var command = new SqlCommand(commandText, connection, transaction))
        {
            command.CommandType = commandType;
            command.Parameters.AddRange(parameters);
            return command.ExecuteNonQuery();
        }
    }
}
