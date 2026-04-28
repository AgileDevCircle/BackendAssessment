using BackendAssessment.Services.Interfaces;

namespace BackendAssessment.Shared
{
    public class Response<T>
    {
        public bool Successful { get; set; }
        public string? Message { get; set; }
        public int StatusCode { get; set; }
        public T? Data { get; set; } = default!;

        // Idempotency specific properties
        public bool IsIdempotentResponse { get; set; }
        public string? ResponseBody { get; set; }

        private Response() { }

        protected Response(string message, int statusCode)
        {
            Message = message;
            StatusCode = statusCode;
            Successful = false;
        }

        protected Response(T data, string message, int statusCode)
        {
            Data = data;
            Message = message;
            StatusCode=statusCode;
            Successful = true;
        }

        public static Response<T> Success(T data, int statusCode = 200)
        {
            return new Response<T>(data, "Operation completed successfully", statusCode);
        }

        public static Response<T> Failure(string message, int statusCode)
        {
            return new Response<T>(message, statusCode);
        }

        public static Response<T> Created(T data)
        {
            return new Response<T>(data, "Resource created successfully", StatusCodes.Status201Created);
        }

        public static Response<T> BadRequest(string message)
        {
            return Failure(message, StatusCodes.Status400BadRequest);
        }

        public static Response<T> NotFound(string message)
        {
            return Failure(message, StatusCodes.Status404NotFound);
        }

        public static Response<T> Conflict(string message)
        {
            return Failure(message, StatusCodes.Status409Conflict);
        }

        public static Response<T> FromIdempotencyResult(IdempotencyResult result)
        {
            return new Response<T>
            {
                Successful = !result.IsConflict,
                StatusCode = result.StatusCode,
                Message = result.IsConflict
                    ? "Idempotency conflict: Request payload mismatch"
                    : "Idempotent response returned",
                IsIdempotentResponse = true,
                ResponseBody = result.ResponseBody,
                Data = default!
            };
        }
    }
}
