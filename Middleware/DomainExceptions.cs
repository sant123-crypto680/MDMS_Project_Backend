namespace MDMS_PRoject_Backend.Middleware;

public class UnauthorizedDomainException(string message) : Exception(message);

public class NotFoundException(string message) : Exception(message);

public class ForbiddenException(string message) : Exception(message);

public class ConflictException(string message) : Exception(message);

public class BusinessRuleException(string message) : Exception(message);
