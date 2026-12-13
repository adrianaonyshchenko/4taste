using System;
using System.Net.Sockets;
using Npgsql;

namespace FourTaste.WPF.Services
{
    public static class ConnectionErrorDetector
    {
        public static bool IsConnectionProblem(Exception? exception)
        {
            for (var current = exception; current is not null; current = current.InnerException)
            {
                if (current is NpgsqlException or SocketException or TimeoutException)
                {
                    return true;
                }
            }

            return false;
        }
    }
}