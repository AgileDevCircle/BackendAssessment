namespace BackendAssessment.Shared
{
    public class PageResponse<T>
    {
        public int Page { get; set; }
        public List<T> Items { get; set; }

        public PageResponse(List<T> data, int page)
        {
            Items = data;
            Page = page;
        }
    }
}
