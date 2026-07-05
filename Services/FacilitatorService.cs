using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class FacilitatorService
{
    public static void AddFacilitator(string? name, string? department)
    {
        DatabaseService.ExecuteNonQuery(
            "INSERT INTO Facilitators (Name, Department) VALUES (@Name, @Department);",
            DatabaseService.Parameter("@Name", name),
            DatabaseService.Parameter("@Department", department));
    }

    public static void UpdateFacilitator(Facilitator facilitator)
    {
        DatabaseService.ExecuteNonQuery(
            "UPDATE Facilitators SET Name = @Name, Department = @Department WHERE Id = @Id;",
            DatabaseService.Parameter("@Name", facilitator.Name),
            DatabaseService.Parameter("@Department", facilitator.Department),
            DatabaseService.Parameter("@Id", facilitator.Id));
    }

    public static void DeleteFacilitator(int id)
    {
        DatabaseService.ExecuteNonQuery(
            "DELETE FROM Facilitators WHERE Id = @Id;",
            DatabaseService.Parameter("@Id", id));
    }

    public static List<Facilitator> GetAllFacilitators()
    {
        var facilitators = new List<Facilitator>();

        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM Facilitators ORDER BY Name;";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            facilitators.Add(new Facilitator
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                Name = reader.IsDBNull(reader.GetOrdinal("Name")) ? null : reader.GetString(reader.GetOrdinal("Name")),
                Department = reader.IsDBNull(reader.GetOrdinal("Department")) ? null : reader.GetString(reader.GetOrdinal("Department"))
            });
        }

        return facilitators;
    }
}
