
using dmc_software.DBContext;
using dmc_software.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using static dmc_software.Models.Requests;
using static dmc_software.Models.Tables;
namespace dmc_software.Controllers
{
    [Route("api/admin")]
    [ApiController]
    [Authorize]
    public class AdminController : ControllerBase
    {
        private readonly AppDbContext _context;

        public AdminController(AppDbContext context)
        {
            _context = context;
        }

        // POST**********************************************************************

        [HttpPost("roles")]
        [AdminOnly]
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
            await AuditLogWriter.Write(_context, User, "Role created", role.RoleName);

            return Ok(new { message = "Role added successfully." });
        }

     
        [HttpPost("departments")]
        [AdminOnly]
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
            await AuditLogWriter.Write(_context, User, "Department created", department.DeptName ?? "");
            return Ok(new { message = "Department added successfully." });
        }

     
        [HttpPost("external-types")]
        [AdminOnly]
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
        [AdminOnly]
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
            await AuditLogWriter.Write(_context, User, "User created", user.UName);

            return Ok(new { message = "User added successfully." });
        }

        [HttpPost("actions")]
        [AdminOnly]
        public async Task<IActionResult> AddAction(ActionRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.ActionName))
                return BadRequest("Action name is required.");

            if (await _context.Actions.AnyAsync(x =>
                x.ActionName.ToLower() == request.ActionName.Trim().ToLower()))
                return BadRequest("Action already exists.");

            var action = new Actions
            {
                ActionName = request.ActionName.Trim()
            };

            _context.Actions.Add(action);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Action added successfully.",
                actionId = action.ActionId
            });
        }

        [HttpPost("document-types")]
        [AdminOnly]
        public async Task<IActionResult> AddDocumentType([FromBody] DocumentTypeRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.DocTypeCode) ||
                string.IsNullOrWhiteSpace(request.DocTypeName))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Document type code and name are required."
                });
            }

            // Check duplicate code
            bool codeExists = await _context.DocumentTypes
                .AnyAsync(x => x.DocTypeCode.ToLower() == request.DocTypeCode.Trim().ToLower());

            if (codeExists)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Document type code already exists."
                });
            }

            // Check department exists
            bool departmentExists = await _context.Departments
                .AnyAsync(x => x.DeptId == request.DeptId);

            if (!departmentExists)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Department not found."
                });
            }

            var documentType = new DocumentTypes
            {
                DocTypeCode = request.DocTypeCode.Trim(),
                DocTypeName = request.DocTypeName.Trim(),
                DeptId = request.DeptId,
                Status = request.Status
            };

            _context.DocumentTypes.Add(documentType);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(
                _context,
                User,
                "Document type created",
                $"{documentType.DocTypeName} ({documentType.DocTypeCode})");

            return Ok(new
            {
                success = true,
                message = "Document type added successfully.",
                documentTypeId = documentType.DocTypeId
            });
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

        [HttpGet("actions")]
        public async Task<IActionResult> GetActions()
        {
            var actions = await _context.Actions
                .AsNoTracking()
                .Select(x => new
                {
                    x.ActionId,
                    x.ActionName
                })
                .ToListAsync();

            return Ok(actions);
        }

        [HttpGet("permissions/bulk")]
        public async Task<IActionResult> GetBulkPermissions([FromQuery] List<int> userIds)
        {
            if (userIds == null || !userIds.Any())
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Please select at least one user."
                });
            }

            userIds = userIds.Distinct().ToList();

            // Check selected users
            var existingUsers = await _context.Users
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => x.UserId)
                .ToListAsync();

            if (existingUsers.Count != userIds.Count)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "One or more users were not found."
                });
            }

            // Get all actions
            var actions = await _context.Actions
                .AsNoTracking()
                .Select(x => new
                {
                    x.ActionId,
                    x.ActionName
                })
                .ToListAsync();

            // Get existing permissions
            var permissions = await _context.Permissions
                .AsNoTracking()
                .Where(x => userIds.Contains(x.UId))
                .ToListAsync();

            // Return permissions separately for each user
            var result = userIds.Select(userId => new
            {
                UserId = userId,

                Permissions = actions.Select(action =>
                {
                    var permission = permissions.FirstOrDefault(x =>
                        x.UId == userId &&
                        x.ActionId == action.ActionId);

                    return new
                    {
                        action.ActionId,
                        action.ActionName,
                        IsAllowed = permission?.IsAllowed ?? false
                    };
                }).ToList()
            }).ToList();

            return Ok(new
            {
                success = true,
                users = result
            });
        }

        [HttpGet("document-types")]
        public async Task<IActionResult> GetDocumentTypes()
        {
            var documentTypes = await (
                from doc in _context.DocumentTypes.AsNoTracking()
                join dept in _context.Departments.AsNoTracking()
                    on doc.DeptId equals dept.DeptId
                select new
                {
                    doc.DocTypeId,
                    doc.DocTypeCode,
                    doc.DocTypeName,
                    doc.DeptId,
                    dept.DeptName,
                    doc.Status
                }
            ).ToListAsync();

            return Ok(documentTypes);
        }

        // UPDATE **********************************************************************

        [HttpPut("users/{userId}/status")]
        [AdminOnly(IncludeManagement = true)]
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
                await AuditLogWriter.Write(_context, User, "User approved", user.UName);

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
                await AuditLogWriter.Write(_context, User, "User deleted", user.UName);

                return Ok(new
                {
                    message = "User rejected and deleted successfully",
                    userId = userId,
                    status = false
                });
            }
        }

        [HttpPut("users/{id}")]
        [AdminOnly]
        public async Task<IActionResult> UpdateUser(int id,[FromBody] UpdateUserRequest request)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(x => x.UserId == id);

            if (user == null)
                return NotFound("User not found.");

            var previousName = user.UName;

            // Check duplicate email
            if (await _context.Users.AnyAsync(x =>
                x.Email == request.Email && x.UserId != id))
            {
                return BadRequest("Email already exists.");
            }

            // Validate Internal User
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
                {
                    return BadRequest("Department not found.");
                }

                if (!await _context.Roles.AnyAsync(x =>
                    x.RoleId == request.RoleId))
                {
                    return BadRequest("Role not found.");
                }
            }
            else
            {
                // Validate External User
                if (string.IsNullOrWhiteSpace(request.OrganizationName) ||
                    request.ExternalTypId == null)
                {
                    return BadRequest(
                        "External users require Organization Name and External Type.");
                }

                if (!await _context.ExternalTypes.AnyAsync(x =>
                    x.ExternalTypId == request.ExternalTypId))
                {
                    return BadRequest("External type not found.");
                }
            }

            // Update user details
            user.EmployeeId = request.UserType ? request.EmployeeId : null;
            user.UName = request.UName;
            user.Email = request.Email;
            user.UserType = request.UserType;

            user.DeptId = request.UserType ? request.DeptId : null;
            user.RoleId = request.UserType ? request.RoleId : null;

            user.OrganizationName = request.UserType
                ? null : request.OrganizationName;

            user.ExternalTypId = request.UserType
                ? null : request.ExternalTypId;

            user.Status = request.Status;

            await _context.SaveChangesAsync();
            var nextName = user.UName ?? "";
            var userDetail = string.Equals(previousName, nextName, StringComparison.OrdinalIgnoreCase)
                ? nextName
                : $"{previousName} -> {nextName}";
            await AuditLogWriter.Write(_context, User, "User updated", userDetail);

            return Ok(new
            {
                success = true,
                message = "User updated successfully."
            });
        }

        [HttpPut("users/{id}/change-password")]
        [AdminOnly]
        public async Task<IActionResult> ChangePassword(int id,[FromBody] ChangePasswordRequest request)
        {
            // Check Admin password
            if (string.IsNullOrWhiteSpace(request.AdminPassword))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Admin password is required."
                });
            }

            // Get active Admin users (RoleId = 2)
            var admins = await _context.Users
     .Include(x => x.Role)
     .Where(x => x.Status && x.Role != null && x.Role.RoleName == "Admin")
     .ToListAsync();

            var hasher = new PasswordHasher<Users>();
            var isAdminPasswordValid = admins.Any(x =>
                PasswordMatches(x, request.AdminPassword, hasher));

            if (!isAdminPasswordValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Incorrect Admin password."
                });
            }

            // Find selected user
            var user = await _context.Users
                .FirstOrDefaultAsync(x => x.UserId == id);

            if (user == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "User not found."
                });
            }

            // Validate new password
            if (string.IsNullOrWhiteSpace(request.NewPassword) ||
                request.NewPassword.Length < 8)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Password must contain at least 8 characters."
                });
            }

            if (request.NewPassword != request.ConfirmPassword)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Passwords do not match."
                });
            }

            // Update selected user's password
            user.Password = BCrypt.Net.BCrypt.HashPassword(
                request.NewPassword);

            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "Password changed", user.UName);

            return Ok(new
            {
                success = true,
                message = "User password changed successfully."
            });
        }

        [HttpPut("permissions/bulk")]
        [AdminOnly]
        public async Task<IActionResult> UpdateBulkPermissions([FromBody] BulkPermissionRequest request)
        {
            // Check request
            if (request.Users == null || !request.Users.Any())
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Please select at least one user."
                });
            }

            // Check duplicate users
            if (request.Users.Select(x => x.UserId).Distinct().Count()
                != request.Users.Count)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Duplicate users are not allowed."
                });
            }

            // Check duplicate actions for each user
            foreach (var user in request.Users)
            {
                if (user.Permissions == null)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = $"Permissions are required for user {user.UserId}."
                    });
                }

                if (user.Permissions.Select(x => x.ActionId).Distinct().Count()
                    != user.Permissions.Count)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = $"Duplicate actions found for user {user.UserId}."
                    });
                }
            }

            // Check selected users exist
            var userIds = request.Users.Select(x => x.UserId).ToList();

            var existingUsers = await _context.Users
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => x.UserId)
                .ToListAsync();

            if (existingUsers.Count != userIds.Count)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "One or more users were not found."
                });
            }

            // Check action IDs exist
            var actionIds = request.Users
                .SelectMany(x => x.Permissions)
                .Select(x => x.ActionId)
                .Distinct()
                .ToList();

            var existingActions = await _context.Actions
                .Where(x => actionIds.Contains(x.ActionId))
                .Select(x => x.ActionId)
                .ToListAsync();

            if (existingActions.Count != actionIds.Count)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "One or more actions were not found."
                });
            }

            // Get existing permissions of selected users
            var oldPermissions = await _context.Permissions
                .Where(x => userIds.Contains(x.UId))
                .ToListAsync();

            // Remove old permissions
            _context.Permissions.RemoveRange(oldPermissions);

            // Create new permissions separately for each user
            var newPermissions = request.Users
                .SelectMany(user => user.Permissions.Select(permission =>
                    new Permissions
                    {
                        UId = user.UserId,
                        ActionId = permission.ActionId,
                        IsAllowed = permission.IsAllowed
                    }))
                .ToList();

            _context.Permissions.AddRange(newPermissions);

            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(
                _context,
                User,
                "Permission set",
                $"Account permissions updated for {request.Users.Count} user{(request.Users.Count == 1 ? "" : "s")}");

            return Ok(new
            {
                success = true,
                message = "Permissions updated successfully.",
                totalUsers = request.Users.Count,
                totalPermissions = newPermissions.Count
            });
        }

        
        
        [HttpPut("departments/{id}")]
        [AdminOnly]
        public async Task<IActionResult> UpdateDepartment(int id, DepartmentRequest request)
        {
            var department = await _context.Departments
                .FirstOrDefaultAsync(item => item.DeptId == id);
            if (department == null)
                return NotFound(new { message = "Department not found." });

            var previousName = department.DeptName;
            var previousCode = department.DeptCode;
            var code = request.DeptCode?.Trim() ?? "";
            var name = request.DeptName?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                return BadRequest(new { message = "Department code and name are required." });

            bool codeTaken = await _context.Departments.AnyAsync(item =>
                item.DeptId != id && item.DeptCode.ToLower() == code.ToLower());
            if (codeTaken)
                return BadRequest(new { message = "Department code already exists." });

            department.DeptCode = code;
            department.DeptName = name;
            department.Status = request.Status;
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(
                _context,
                User,
                "Department updated",
                ChangedText(previousName, name, previousCode, code));
            return Ok(new { message = "Department updated." });
        }

        [HttpPut("document-types/{id}")]
        [AdminOnly]
        public async Task<IActionResult> UpdateDocumentType(int id, DocumentTypeRequest request)
        {
            var documentType = await _context.DocumentTypes
                .FirstOrDefaultAsync(item => item.DocTypeId == id);
            if (documentType == null)
                return NotFound(new { message = "Document type not found." });

            var previousName = documentType.DocTypeName;
            var previousCode = documentType.DocTypeCode;
            var code = request.DocTypeCode?.Trim() ?? "";
            var name = request.DocTypeName?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                return BadRequest(new { message = "Document type code and name are required." });

            bool departmentExists = await _context.Departments
                .AnyAsync(item => item.DeptId == request.DeptId);
            if (!departmentExists)
                return BadRequest(new { message = "Department not found." });

            bool codeTaken = await _context.DocumentTypes.AnyAsync(item =>
                item.DocTypeId != id && item.DocTypeCode.ToLower() == code.ToLower());
            if (codeTaken)
                return BadRequest(new { message = "Document type code already exists." });

            documentType.DocTypeCode = code;
            documentType.DocTypeName = name;
            documentType.DeptId = request.DeptId;
            documentType.Status = request.Status;
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(
                _context,
                User,
                "Document type updated",
                ChangedText(previousName, name, previousCode, code));
            return Ok(new { message = "Document type updated." });
        }

        // DELETE ***********************************************************************

        [HttpDelete("external-types/{id}")]
        [AdminOnly]
        public async Task<IActionResult> DeleteExternalType(int id)
        {
            var externalType = await _context.ExternalTypes
                .FirstOrDefaultAsync(item => item.ExternalTypId == id);
            if (externalType == null)
                return NotFound(new { message = "External type not found." });

            if (await _context.Users.AnyAsync(user => user.ExternalTypId == id))
            {
                return BadRequest(new
                {
                    message = "This external type is still assigned to users, so it stays."
                });
            }

            var name = externalType.ExternalTypName;
            _context.ExternalTypes.Remove(externalType);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "External type deleted", name);
            return Ok(new { message = "External type removed." });
        }

        [HttpDelete("roles/{id}")]
        [AdminOnly]
        public async Task<IActionResult> DeleteRole(int id)
        {
            var role = await _context.Roles.FirstOrDefaultAsync(item => item.RoleId == id);
            if (role == null)
                return NotFound(new { message = "Role not found." });

            if (await _context.Users.AnyAsync(user => user.RoleId == id))
                return BadRequest(new { message = "This role is still assigned to users, so it stays." });

            var name = role.RoleName;
            _context.Roles.Remove(role);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "Role deleted", name);
            return Ok(new { message = "Role removed." });
        }

        [HttpDelete("departments/{id}")]
        [AdminOnly]
        public async Task<IActionResult> DeleteDepartment(int id)
        {
            var department = await _context.Departments
                .FirstOrDefaultAsync(item => item.DeptId == id);
            if (department == null)
                return NotFound(new { message = "Department not found." });

            bool usedByUsers = await _context.Users.AnyAsync(user => user.DeptId == id);
            bool usedByDocuments = await _context.Documents.AnyAsync(document => document.DeptId == id);
            bool usedByTypes = await _context.DocumentTypes.AnyAsync(type => type.DeptId == id);
            if (usedByUsers || usedByDocuments || usedByTypes)
            {
                return BadRequest(new
                {
                    message = "This department is still used by users or documents, so it stays."
                });
            }

            var name = department.DeptName;
            _context.Departments.Remove(department);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "Department deleted", name ?? "");
            return Ok(new { message = "Department removed." });
        }

        [HttpDelete("document-types/{id}")]
        [AdminOnly]
        public async Task<IActionResult> DeleteDocumentType(int id)
        {
            var documentType = await _context.DocumentTypes
                .FirstOrDefaultAsync(item => item.DocTypeId == id);
            if (documentType == null)
                return NotFound(new { message = "Document type not found." });

            if (await _context.Documents.AnyAsync(document => document.DocumentTypeId == id))
            {
                return BadRequest(new
                {
                    message = "This document type is still used by documents, so it stays."
                });
            }

            var access = await _context.DocumentAccess
                .Where(row => row.Scope == "Type" && row.TargetId == id)
                .ToListAsync();
            if (access.Count > 0) _context.DocumentAccess.RemoveRange(access);

            var label = $"{documentType.DocTypeName} ({documentType.DocTypeCode})";
            _context.DocumentTypes.Remove(documentType);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "Document type deleted", label);
            return Ok(new { message = "Document type removed." });
        }

        [HttpDelete("users/{id}")]
        [AdminOnly]
        public async Task<IActionResult> DeleteUser(int id, [FromBody] DeleteUserRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.AdminPassword))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Admin password is required."
                });
            }

            var admins = await _context.Users
                .Include(x => x.Role)
                .Where(x => x.Status && x.Role != null && x.Role.RoleName == "Admin")
                .ToListAsync();

            var hasher = new PasswordHasher<Users>();
            var isAdminPasswordValid = admins.Any(x =>
                PasswordMatches(x, request.AdminPassword, hasher));

            if (!isAdminPasswordValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Incorrect Admin password."
                });
            }

            var user = await _context.Users
                .FirstOrDefaultAsync(x => x.UserId == id);

            if (user == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "User not found."
                });
            }

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "User deleted", user.UName);

            return Ok(new
            {
                success = true,
                message = "User deleted successfully."
            });
        }


        //----------------------------------------------------------------------------------------------
        static string ChangedText(string beforeName, string afterName, string beforeCode, string afterCode)
        {
            var parts = new List<string>();
            if (!string.Equals(beforeName?.Trim(), afterName?.Trim(), StringComparison.OrdinalIgnoreCase))
                parts.Add($"{beforeName} -> {afterName}");
            if (!string.Equals(beforeCode?.Trim(), afterCode?.Trim(), StringComparison.OrdinalIgnoreCase))
                parts.Add($"{beforeCode} -> {afterCode}");
            if (parts.Count == 0) return afterName ?? "";
            return string.Join(", ", parts);
        }

        static bool PasswordMatches(Users user,string password,PasswordHasher<Users> hasher)
        {
            var stored = user.Password ?? "";
            if (stored.StartsWith("$2"))
            {
                try { return BCrypt.Net.BCrypt.Verify(password, stored); }
                catch { return false; }
            }

            try
            {
                var result = hasher.VerifyHashedPassword(user, stored, password);
                return result == PasswordVerificationResult.Success
                    || result == PasswordVerificationResult.SuccessRehashNeeded;
            }
            catch
            {
                return false;
            }
        }

    }
}
