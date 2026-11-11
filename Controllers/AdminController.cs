
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using dmc_software.DBContext;
using static dmc_software.Models.Tables;
using static dmc_software.Models.Requests;
namespace dmc_software.Controllers
{
    [Route("api/admin")]
    [ApiController]
    public class AdminController : ControllerBase
    {
        private readonly AppDbContext _context;

        public AdminController(AppDbContext context)
        {
            _context = context;
        }

        // POST**********************************************************************
        
        [HttpPost("roles")]
        public async Task<IActionResult> AddRole(RoleRequest request)
        {
            if (await _context.Roles.AnyAsync(x => x.RoleName == request.RoleName))
                return BadRequest("Role name already exists.");

            var role = new Roles
            {
                RoleName = request.RoleName
            };

            _context.Roles.Add(role);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Role added successfully." });
        }

     
        [HttpPost("departments")]
        public async Task<IActionResult> AddDepartment(DepartmentRequest request)
        {
            var department = new Departments
            {
     
                DeptCode = request.DeptCode,
                DeptName = request.DeptName,
                Status = request.Status
            };

            _context.Departments.Add(department);
            await _context.SaveChangesAsync();
            return Ok(new { message = "Department added successfully." });
        }

     
        [HttpPost("external-types")]
        public async Task<IActionResult> AddExternalType(ExternalTypeRequest request)
        {
            var externalType = new ExternalType
            {
                ExternalTypName = request.ExternalTypName
            };

            _context.ExternalTypes.Add(externalType);
            await _context.SaveChangesAsync();

            return Ok(new { message = "External type added successfully." });
        }

      
        [HttpPost("users")]
        public async Task<IActionResult> AddUser(UserRequest request)
        {
    
            if (await _context.Users.AnyAsync(x => x.Email == request.Email))
                return BadRequest("Email already exists.");
            if (request.UserType)
            {
                if (string.IsNullOrWhiteSpace(request.EmployeeId) ||
                    request.DeptId == null ||
                    request.RoleId == null)
                {
                    return BadRequest(
                        "Internal users require Employee ID, Department and Role.");
                }

                if (!await _context.Departments.AnyAsync(x =>
                    x.DeptId == request.DeptId))
                    return BadRequest("Department not found.");

                if (!await _context.Roles.AnyAsync(x =>
                    x.RoleId == request.RoleId))
                    return BadRequest("Role not found.");
            }
            else
            {
                if (string.IsNullOrWhiteSpace(request.OrganizationName) ||
                    request.ExternalTypId == null)
                {
                    return BadRequest(
                        "External users require Organization Name and External Type.");
                }

                if (!await _context.ExternalTypes.AnyAsync(x =>
                    x.ExternalTypId == request.ExternalTypId))
                    return BadRequest("External type not found.");
            }

            var user = new Users
            {
     
                EmployeeId = request.UserType ? request.EmployeeId : null,
                UName = request.UName,
                Email = request.Email,
                UserType = request.UserType,

                DeptId = request.UserType ? request.DeptId : null,
                RoleId = request.UserType ? request.RoleId : null,

                OrganizationName = request.UserType
                    ? null : request.OrganizationName,

                ExternalTypId = request.UserType
                    ? null : request.ExternalTypId,

                Status = request.Status,
                CreateAt = DateTime.Now
            };
            var passwordHasher = new PasswordHasher<Users>();
            user.Password = passwordHasher.HashPassword(
                user, request.Password);

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return Ok(new { message = "User added successfully." });
        }


        // GET **********************************************************************

        [HttpGet("users")]
        public async Task<IActionResult> GetUsers()
        {
            var users = await _context.Users
                .AsNoTracking()
                .Include(x => x.Role)
                .Include(x => x.Department)
                .Include(x => x.ExternalType)
                .Select(x => new
                {
                    x.UserId,
                    x.EmployeeId,
                    x.UName,
                    x.Email,

                    UserType = x.UserType ? "Internal" : "External",

                    Department = x.Department == null ? null : new
                    {
                        x.Department.DeptId,
                        x.Department.DeptCode,
                        x.Department.DeptName
                    },

                    Role = x.Role == null ? null : new
                    {
                        x.Role.RoleId,
                        x.Role.RoleName
                    },

                    ExternalType = x.ExternalType == null ? null : new
                    {
                        x.ExternalType.ExternalTypId,
                        x.ExternalType.ExternalTypName
                    },

                    x.OrganizationName,
                    x.Status,
                    x.CreateAt
                })
                .ToListAsync();

            return Ok(users);
        }

        [HttpGet("roles")]
        public async Task<IActionResult> GetRoles()
        {
            var roles = await _context.Roles
                .AsNoTracking()
                .Select(x => new
                {
                    x.RoleId,
                    x.RoleName
                })
                .ToListAsync();

            return Ok(roles);
        }
        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = await _context.Departments
                .AsNoTracking()
                .Select(x => new
                {
                    x.DeptId,
                    x.DeptCode,
                    x.DeptName,
                    x.Status
                })
                .ToListAsync();

            return Ok(departments);
        }
        [HttpGet("external-types")]
        public async Task<IActionResult> GetExternalTypes()
        {
            var externalTypes = await _context.ExternalTypes
                .AsNoTracking()
                .Select(x => new
                {
                    x.ExternalTypId,
                    x.ExternalTypName
                })
                .ToListAsync();

            return Ok(externalTypes);
        }

        // UPDATE **********************************************************************

        [HttpPut("users/{userId}/status")]
        public async Task<IActionResult> UpdateUserStatus(int userId, [FromBody] bool status)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(x => x.UserId == userId);

            if (user == null)
            {
                return NotFound(new
                {
                    message = "User not found"
                });
            }

            if (status)
            {
                user.Status = true;

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "User approved successfully",
                    userId = user.UserId,
                    status = true
                });
            }
            else
            {
                _context.Users.Remove(user);

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "User rejected and deleted successfully",
                    userId = userId,
                    status = false
                });
            }
        }
    }
}
