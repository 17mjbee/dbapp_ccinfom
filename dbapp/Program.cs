using MySql.Data.MySqlClient;
using System;

namespace dbapp
{
    class Program
    {
        private static readonly string[] MainMenuOptions =
        {
            "Station Management & Asset Registration",
            "Fault Reporting & Resolution Review",
            "Work Orders & Technician Effort Logs",
            "Verification Management",
            "Reports",
            "Exit"
        };

        private static readonly string[] ReportOptions =
        {
            "Fault Reports by Station",
            "Fault Reporting by Asset",
            "Recorded Technician Effort by Station and Work Kind",
            "Verification Visits by Station & Verdict",
            "Back"
        };

        static void Main(string[] args)
        {
            string connectionString = "Server=localhost;Port=3306;Database=g14_lrtmaint;Uid=root;Pwd=p@ssword;";
            using (var connection = new MySqlConnection(connectionString))
            {
                connection.Open();

                using var cmd = new MySqlCommand("SELECT VERSION();", connection);
                Console.WriteLine($"MySQL version: {cmd.ExecuteScalar()}");
            }

            ShowMainMenu();
        }

        private static void ShowMainMenu()
        {
            bool running = true;

            while (running)
            {
                int selection = ShowMenu("MRT-3 Fault Reporting Database", MainMenuOptions);

                switch (selection)
                {
                    case 0:
                    case 1:
                    case 2:
                    case 3:
                        ShowPlaceholder(MainMenuOptions[selection]);
                        break;
                    case 4:
                        ShowReportsMenu();
                        break;
                    case 5:
                    case -1:
                        running = false;
                        break;
                }
            }

            Console.WriteLine("Goodbye.");
        }

        private static void ShowReportsMenu()
        {
            bool showingReports = true;

            while (showingReports)
            {
                int selection = ShowMenu("Reports", ReportOptions);

                if (selection == -1 || selection == ReportOptions.Length - 1)
                {
                    showingReports = false;
                }
                else if (selection >= 0)
                {
                    ShowPlaceholder($"{ReportOptions[selection]} report");
                }
            }
        }

        private static void ShowPlaceholder(string featureName)
        {
            Console.WriteLine();
            Console.WriteLine($"{featureName} is boilerplate and has not been implemented yet.");
            Console.WriteLine("Press Enter to return to the menu.");
            Console.ReadLine();
        }

        private static int ShowMenu(string title, string[] options)
        {
            Console.WriteLine();
            Console.WriteLine($"=== {title} ===");

            for (int i = 0; i < options.Length; i++)
            {
                Console.WriteLine($"{i + 1}. {options[i]}");
            }

            while (true)
            {
                Console.Write("Select an option: ");
                string? input = Console.ReadLine();

                if (input is null)
                {
                    return -1;
                }

                if (int.TryParse(input, out int selection) &&
                    selection >= 1 &&
                    selection <= options.Length)
                {
                    return selection - 1;
                }

                Console.WriteLine($"Enter a number from 1 to {options.Length}.");
            }
        }
    }
}
