
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Pet;
using VetConnect.Web.ViewModels.Vaccination;

namespace VetConnect.Tests;

public class VaccinationManagementTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    private readonly VaccinationManagementService _service;
    private readonly PetManagementService _petService;

    public VaccinationManagementTests()
    {
        _connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        _connection.Open();

        var services = new ServiceCollection();

        services.AddLogging();

        services.AddDbContext<ApplicationDbContext>(
            options => options.UseSqlite(_connection));

        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();

        _context = _scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        _userManager = _scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        _roleManager = _scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();

        _context.Database.Migrate();

        var seedService = new ClinicSeedService(_context);
        seedService.Seed();

        var ownershipService =
            new ResourceOwnershipService(_context);

        _service = new VaccinationManagementService(
            _context, ownershipService);

        _petService = new PetManagementService(
            _context, ownershipService, _userManager);
    }

    // Klinik saat dilimine göre bugünün tarihi.
    private DateOnly Today()
    {
        var timeZone = AppointmentService
            .ResolveClinicTimeZone("Europe/Istanbul");

        return DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, timeZone));
    }

    // Test kullanıcısının oturum ve rol bilgileri.
    private ClaimsPrincipal CreateActor(
        string role, string userId)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        };

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "Test"));
    }

    // Identity üzerinden test hesabı oluştur.
    private async Task<ApplicationUser> CreateUserAsync(
        string name,
        string email,
        string role,
        bool isActive = true)
    {
        if (!await _roleManager.RoleExistsAsync(role))
        {
            var roleResult = await _roleManager.CreateAsync(
                new IdentityRole(role));

            Assert.True(roleResult.Succeeded);
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = name,
            IsActive = isActive
        };

        var result = await _userManager.CreateAsync(user);

        Assert.True(result.Succeeded);

        result = await _userManager.AddToRoleAsync(
            user, role);

        Assert.True(result.Succeeded);

        return user;
    }

    // Admin test hesabı oluştur.
    private async Task<ClaimsPrincipal> CreateAdminAsync()
    {
        var admin = await CreateUserAsync(
            "Test Admin",
            "admin@test.local",
            AppRoles.Admin);

        return CreateActor(AppRoles.Admin, admin.Id);
    }

    // Veteriner test hesabı oluştur.
    private async Task<Veterinarian> CreateVeterinarianAsync(
        string number,
        bool isActive = true)
    {
        var user = await CreateUserAsync(
            "Test Veteriner " + number,
            "vet" + number + "@test.local",
            AppRoles.Veterinarian);

        var clinic = await _context.Clinics.SingleAsync();

        var veterinarian = new Veterinarian
        {
            ClinicId = clinic.Id,
            UserId = user.Id,
            LicenseNumber = "VET-TEST-" + number,
            IsActive = isActive
        };

        _context.Veterinarians.Add(veterinarian);
        await _context.SaveChangesAsync();

        return veterinarian;
    }

    // Test için evcil hayvan oluştur.
    private async Task<Pet> CreatePetAsync(
        ApplicationUser owner,
        string name = "Boncuk",
        bool isActive = true,
        DateOnly? birthDate = null)
    {
        var pet = new Pet
        {
            OwnerId = owner.Id,
            Name = name,
            Species = "Kedi",
            BirthDate = birthDate,
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.Pets.Add(pet);
        await _context.SaveChangesAsync();

        return pet;
    }

    // Geçerli aşı formu oluştur.
    private VaccinationCreateViewModel CreateModel(
        int petId,
        int? veterinarianId = null)
    {
        return new VaccinationCreateViewModel
        {
            PetId = petId,
            VeterinarianId = veterinarianId,
            VaccineName = "Karma Asi",
            AdministeredDate = Today().AddDays(-7),
            NextDueDate = Today().AddDays(20),
            BatchNumber = "VAC-001",
            Notes = "Test kaydi"
        };
    }

    // Test veritabanına aşı kaydı ekle.
    private async Task<VaccinationRecord> SeedVaccinationAsync(
        Pet pet,
        int? veterinarianId = null,
        DateOnly? nextDueDate = null)
    {
        var vaccination = new VaccinationRecord
        {
            PetId = pet.Id,
            VeterinarianId = veterinarianId,
            VaccineName = "Karma Asi",
            AdministeredDate = Today().AddDays(-60),
            NextDueDate = nextDueDate,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.VaccinationRecords.Add(vaccination);
        await _context.SaveChangesAsync();

        return vaccination;
    }

    // TEST 1:
    // Admin veterinerli veya veterinersiz aşı kaydedebilir.
    [Fact]
    public async Task CreateVaccination_AdminCanCreateRecords()
    {
        var admin = await CreateAdminAsync();

        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var veterinarian =
            await CreateVeterinarianAsync("001");

        var inactiveVeterinarian =
            await CreateVeterinarianAsync("002", false);

        var model = CreateModel(
            pet.Id, veterinarian.Id);

        var result = await _service
            .CreateVaccinationAsync(admin, model);

        Assert.True(result.Succeeded);

        // Dış klinikte uygulanmış aşı.
        model.VeterinarianId = null;

        result = await _service
            .CreateVaccinationAsync(admin, model);

        Assert.True(result.Succeeded);

        // Pasif veteriner seçilememeli.
        model.VeterinarianId = inactiveVeterinarian.Id;

        result = await _service
            .CreateVaccinationAsync(admin, model);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.ValidationError,
            result.StatusCode);

        _context.ChangeTracker.Clear();

        var records = await _context.VaccinationRecords
            .OrderBy(v => v.Id)
            .ToListAsync();

        Assert.Equal(2, records.Count);

        Assert.Equal(
            veterinarian.Id,
            records[0].VeterinarianId);

        Assert.Null(records[1].VeterinarianId);
    }

    // TEST 2:
    // Veteriner başka veteriner adına kayıt oluşturamaz.
    [Fact]
    public async Task CreateVaccination_UsesCurrentVeterinarian()
    {
        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var firstVet =
            await CreateVeterinarianAsync("001");

        var secondVet =
            await CreateVeterinarianAsync("002");

        var actor = CreateActor(
            AppRoles.Veterinarian, firstVet.UserId);

        // Bilerek başka veterinerin ID'sini gönder.
        var model = CreateModel(pet.Id, secondVet.Id);

        var result = await _service
            .CreateVaccinationAsync(actor, model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = await _context.VaccinationRecords
            .SingleAsync();

        Assert.Equal(firstVet.Id, saved.VeterinarianId);

        Assert.NotEqual(
            secondVet.Id, saved.VeterinarianId);
    }

    // TEST 3:
    // Member yalnızca kendi hayvanının aşılarını görebilir.
    [Fact]
    public async Task Vaccination_MemberHasReadOnlyOwnPetAccess()
    {
        var first = await CreateUserAsync(
            "Birinci Uye",
            "first@test.local",
            AppRoles.Member);

        var second = await CreateUserAsync(
            "Ikinci Uye",
            "second@test.local",
            AppRoles.Member);

        var ownPet = await CreatePetAsync(
            first, "Boncuk");

        var otherPet = await CreatePetAsync(
            second, "Pamuk");

        var ownRecord = await SeedVaccinationAsync(
            ownPet, nextDueDate: Today().AddDays(10));

        var otherRecord = await SeedVaccinationAsync(
            otherPet, nextDueDate: Today().AddDays(10));

        var actor = CreateActor(
            AppRoles.Member, first.Id);

        var records = await _service
            .GetVaccinationsAsync(actor);

        var visible = Assert.Single(records);

        Assert.Equal(ownRecord.Id, visible.Id);
        Assert.False(visible.CanManage);

        var upcoming = await _service
            .GetUpcomingVaccinationsAsync(actor);

        Assert.Equal(
            ownRecord.Id, Assert.Single(upcoming).Id);

        Assert.Null(await _service
            .GetVaccinationByIdAsync(
                actor, otherRecord.Id));

        Assert.Empty(await _service
            .GetVaccinationsAsync(
                actor, otherPet.Id));

        Assert.Null(await _service
            .GetCreateModelAsync(actor));

        Assert.Null(await _service
            .GetEditModelAsync(actor, ownRecord.Id));

        var createResult = await _service
            .CreateVaccinationAsync(
                actor, CreateModel(ownPet.Id));

        var updateResult = await _service
            .UpdateVaccinationAsync(
                actor, ownRecord.Id,
                CreateModel(ownPet.Id));

        var deleteResult = await _service
            .DeleteVaccinationAsync(
                actor, ownRecord.Id);

        foreach (var result in new[]
        {
            createResult,
            updateResult,
            deleteResult
        })
        {
            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.Forbidden,
                result.StatusCode);
        }

        Assert.Equal(
            2, await _context.VaccinationRecords.CountAsync());
    }

    // TEST 4:
    // Veteriner sadece kendi aşı kayıtlarını yönetebilir.
    [Fact]
    public async Task Vaccination_VeterinarianManagesOwnRecords()
    {
        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var firstVet =
            await CreateVeterinarianAsync("001");

        var secondVet =
            await CreateVeterinarianAsync("002");

        var ownRecord = await SeedVaccinationAsync(
            pet, firstVet.Id);

        var otherRecord = await SeedVaccinationAsync(
            pet, secondVet.Id);

        var actor = CreateActor(
            AppRoles.Veterinarian, firstVet.UserId);

        var records = await _service
            .GetVaccinationsAsync(actor);

        Assert.Equal(2, records.Count);

        Assert.True(records.Single(
            v => v.Id == ownRecord.Id).CanManage);

        Assert.False(records.Single(
            v => v.Id == otherRecord.Id).CanManage);

        Assert.Null(await _service
            .GetEditModelAsync(actor, otherRecord.Id));

        var model = CreateModel(pet.Id);

        var updateResult = await _service
            .UpdateVaccinationAsync(
                actor, otherRecord.Id, model);

        var deleteResult = await _service
            .DeleteVaccinationAsync(
                actor, otherRecord.Id);

        Assert.False(updateResult.Succeeded);
        Assert.False(deleteResult.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            updateResult.StatusCode);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            deleteResult.StatusCode);

        // Kendi kaydını güncelleyebilmeli.
        updateResult = await _service
            .UpdateVaccinationAsync(
                actor, ownRecord.Id, model);

        Assert.True(updateResult.Succeeded);

        // Kendi kaydını silebilmeli.
        deleteResult = await _service
            .DeleteVaccinationAsync(
                actor, ownRecord.Id);

        Assert.True(deleteResult.Succeeded);

        _context.ChangeTracker.Clear();

        var remaining = await _context.VaccinationRecords
            .SingleAsync();

        Assert.Equal(otherRecord.Id, remaining.Id);
    }

    // TEST 5:
    // Geçersiz form bilgileri engellenmeli.
    [Fact]
    public async Task CreateVaccination_ValidatesFormAndDates()
    {
        var admin = await CreateAdminAsync();

        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var today = Today();

        var invalidModels = new[]
        {
            new VaccinationCreateViewModel
            {
                PetId = pet.Id,
                VaccineName = "",
                AdministeredDate = today
            },

            new VaccinationCreateViewModel
            {
                PetId = pet.Id,
                VaccineName = "Karma Asi",
                AdministeredDate = null
            },

            new VaccinationCreateViewModel
            {
                PetId = pet.Id,
                VaccineName = "Karma Asi",
                AdministeredDate = today.AddDays(1)
            },

            new VaccinationCreateViewModel
            {
                PetId = pet.Id,
                VaccineName = "Karma Asi",
                AdministeredDate = today,
                NextDueDate = today
            },

            new VaccinationCreateViewModel
            {
                PetId = pet.Id,
                VaccineName = "Karma Asi",
                AdministeredDate = today,
                NextDueDate = today.AddDays(-1)
            },

            new VaccinationCreateViewModel
            {
                PetId = pet.Id,
                VaccineName = new string('A', 121),
                AdministeredDate = today
            }
        };

        foreach (var model in invalidModels)
        {
            var result = await _service
                .CreateVaccinationAsync(admin, model);

            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.ValidationError,
                result.StatusCode);
        }

        Assert.Empty(_context.VaccinationRecords);

        // Sonraki aşı tarihi isteğe bağlı olmalı.
        var validModel = CreateModel(pet.Id);
        validModel.NextDueDate = null;

        var validResult = await _service
            .CreateVaccinationAsync(admin, validModel);

        Assert.True(validResult.Succeeded);
    }

    // TEST 6:
    // Pasif hayvana yeni aşı eklenemez.
    [Fact]
    public async Task CreateVaccination_RejectsInactivePet()
    {
        var admin = await CreateAdminAsync();

        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var activePet = await CreatePetAsync(
            member, "Boncuk");

        var inactivePet = await CreatePetAsync(
            member, "Pamuk", false);

        var page = await _service
            .GetCreateModelAsync(admin);

        Assert.NotNull(page);

        var option = Assert.Single(page.Pets);

        Assert.Equal(
            activePet.Id.ToString(), option.Value);

        var result = await _service
            .CreateVaccinationAsync(
                admin, CreateModel(inactivePet.Id));

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.ValidationError,
            result.StatusCode);

        Assert.Empty(_context.VaccinationRecords);
    }

    // TEST 7:
    // Yaklaşan aşılar bugün ve sonraki 30 günü kapsamalı.
    [Fact]
    public async Task UpcomingVaccinations_UsesThirtyDayRange()
    {
        var admin = await CreateAdminAsync();

        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var today = Today();

        await SeedVaccinationAsync(
            pet, nextDueDate: today.AddDays(-1));

        var first = await SeedVaccinationAsync(
            pet, nextDueDate: today);

        var second = await SeedVaccinationAsync(
            pet, nextDueDate: today.AddDays(15));

        var third = await SeedVaccinationAsync(
            pet, nextDueDate: today.AddDays(30));

        await SeedVaccinationAsync(
            pet, nextDueDate: today.AddDays(31));

        await SeedVaccinationAsync(
            pet, nextDueDate: null);

        var upcoming = await _service
            .GetUpcomingVaccinationsAsync(admin);

        Assert.Equal(
            new[] { first.Id, second.Id, third.Id },
            upcoming.Select(v => v.Id).ToArray());

        var allRecords = await _service
            .GetVaccinationsAsync(admin);

        Assert.Equal(6, allRecords.Count);
    }

    // TEST 8:
    // Güncelleme ve silme sırasında veri bütünlüğü.
    [Fact]
    public async Task Vaccination_UpdateAndDeletePreserveRelations()
    {
        var admin = await CreateAdminAsync();

        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var otherPet = await CreatePetAsync(
            member, "Pamuk");

        var veterinarian =
            await CreateVeterinarianAsync("001");

        var vaccination = await SeedVaccinationAsync(
            pet, veterinarian.Id);

        var originalCreatedAt = vaccination.CreatedAtUtc;

        // Formdan farklı hayvan bilgisi gönder.
        var model = CreateModel(otherPet.Id);

        model.VaccineName = "Kuduz Asisi";
        model.BatchNumber = "VAC-002";
        model.Notes = "Guncellenen kayit";

        var result = await _service
            .UpdateVaccinationAsync(
                admin, vaccination.Id, model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = await _context.VaccinationRecords
            .SingleAsync();

        Assert.Equal("Kuduz Asisi", saved.VaccineName);
        Assert.Equal("VAC-002", saved.BatchNumber);
        Assert.Equal("Guncellenen kayit", saved.Notes);

        Assert.Equal(pet.Id, saved.PetId);

        Assert.Equal(
            veterinarian.Id, saved.VeterinarianId);

        Assert.Equal(
            originalCreatedAt, saved.CreatedAtUtc);

        // Aşı kaydını sil.
        result = await _service
            .DeleteVaccinationAsync(
                admin, vaccination.Id);

        Assert.True(result.Succeeded);

        Assert.Empty(_context.VaccinationRecords);

        // Hayvan ve veteriner kayıtları silinmemeli.
        Assert.True(await _context.Pets.AnyAsync(
            p => p.Id == pet.Id));

        Assert.True(await _context.Veterinarians.AnyAsync(
            v => v.Id == veterinarian.Id));
    }

    // TEST 9:
    // Doğum tarihi ile aşı tarihi çelişmemeli.
    [Fact]
    public async Task Vaccination_RespectsPetBirthDate()
    {
        var admin = await CreateAdminAsync();

        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var birthDate = Today().AddYears(-1);

        var pet = await CreatePetAsync(
            member, birthDate: birthDate);

        var model = CreateModel(pet.Id);

        // Doğumdan önce aşı yapılamaz.
        model.AdministeredDate = birthDate.AddDays(-1);

        var result = await _service
            .CreateVaccinationAsync(admin, model);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.ValidationError,
            result.StatusCode);

        Assert.Empty(_context.VaccinationRecords);

        // Doğum günü geçerli kabul edilmeli.
        model.AdministeredDate = birthDate;

        result = await _service
            .CreateVaccinationAsync(admin, model);

        Assert.True(result.Succeeded);

        // Doğumdan sonraki tarih de kabul edilmeli.
        model.AdministeredDate = birthDate.AddDays(1);

        result = await _service
            .CreateVaccinationAsync(admin, model);

        Assert.True(result.Succeeded);

        var vaccination = await _context.VaccinationRecords
            .OrderBy(v => v.Id)
            .FirstAsync();

        // Mevcut aşı doğumdan öncesine alınamaz.
        model.AdministeredDate = birthDate.AddDays(-1);

        result = await _service
            .UpdateVaccinationAsync(
                admin, vaccination.Id, model);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.ValidationError,
            result.StatusCode);

        // Hayvanın doğum tarihi aşıdan sonraya alınamaz.
        var petModel = new PetFormViewModel
        {
            Name = pet.Name,
            Species = pet.Species,
            BirthDate = birthDate.AddDays(2)
        };

        result = await _petService
            .UpdatePetAsync(admin, pet.Id, petModel);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.ValidationError,
            result.StatusCode);

        _context.ChangeTracker.Clear();

        var savedPet = await _context.Pets
            .SingleAsync(p => p.Id == pet.Id);

        Assert.Equal(birthDate, savedPet.BirthDate);

        var savedVaccination =
            await _context.VaccinationRecords
                .SingleAsync(v => v.Id == vaccination.Id);

        Assert.Equal(
            birthDate, savedVaccination.AdministeredDate);

        // Doğum tarihi bilinmeyen hayvana aşı eklenebilmeli.
        var unknownBirthPet = await CreatePetAsync(
            member, "Pamuk");

        var unknownBirthModel =
            CreateModel(unknownBirthPet.Id);

        result = await _service
            .CreateVaccinationAsync(
                admin, unknownBirthModel);

        Assert.True(result.Succeeded);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }
}
