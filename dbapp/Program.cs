using MySql.Data.MySqlClient;
using System;

namespace dbapp
{
    class Program
    {
        static void Main(string[] args)
        {
            string connectionString = "Server=localhost;Port=3306;Database=g14_lrtmaint;Uid=root;Pwd=p@ssword;";
            using var connection = new MySqlConnection(connectionString);
            connection.Open();

            using var cmd = new MySqlCommand("SELECT VERSION();", connection);
            Console.WriteLine($"MySQL version: {cmd.ExecuteScalar()}");
        }
    }
}
