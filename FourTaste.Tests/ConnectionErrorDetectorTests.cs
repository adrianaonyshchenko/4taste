using System;
using System.Net.Sockets;
using FourTaste.WPF.Services;
using Npgsql;
using Xunit;

namespace FourTaste.Tests
{
    public class ConnectionErrorDetectorTests
    {
        [Fact]
        public void IsConnectionProblem_ShouldReturnTrue_WhenExceptionIsNpgsql()
        {
            Assert.True(ConnectionErrorDetector.IsConnectionProblem(new NpgsqlException("немає зв'язку")));
        }

        [Fact]
        public void IsConnectionProblem_ShouldReturnTrue_WhenExceptionIsSocketException()
        {
            Assert.True(ConnectionErrorDetector.IsConnectionProblem(new SocketException()));
        }

        [Fact]
        public void IsConnectionProblem_ShouldReturnTrue_WhenExceptionIsTimeout()
        {
            Assert.True(ConnectionErrorDetector.IsConnectionProblem(new TimeoutException()));
        }

        [Fact]
        public void IsConnectionProblem_ShouldReturnTrue_WhenConnectionErrorIsWrappedDeeper()
        {
            var wrapped = new InvalidOperationException("transient", new AggregateException(new NpgsqlException("x")));

            Assert.True(ConnectionErrorDetector.IsConnectionProblem(wrapped));
        }

        [Fact]
        public void IsConnectionProblem_ShouldReturnFalse_WhenExceptionIsUnrelated()
        {
            Assert.False(ConnectionErrorDetector.IsConnectionProblem(new InvalidOperationException("інша помилка")));
        }

        [Fact]
        public void IsConnectionProblem_ShouldReturnFalse_WhenExceptionIsNull()
        {
            Assert.False(ConnectionErrorDetector.IsConnectionProblem(null));
        }
    }
}