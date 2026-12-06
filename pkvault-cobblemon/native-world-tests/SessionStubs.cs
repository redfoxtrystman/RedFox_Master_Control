// Minimal signatures of the PKVault session contract, used only in the
// isolated native tests. Full core compilation uses the real session service.
namespace Microsoft.Extensions.DependencyInjection { public interface IServiceScope {} }
namespace PKVault.Core
{
    public enum DataActionType { MOVE_PKM }
    public record DataActionPayload(DataActionType type,object?[] parameters);
    public class DataUpdateFlags {}
    public class SessionService
    {
        public record ActionRecord(Func<Microsoft.Extensions.DependencyInjection.IServiceScope,DataUpdateFlags,Task<DataActionPayload>> ActionFn,DataActionPayload Payload);
    }
    public interface ISessionService
    {
        List<SessionService.ActionRecord> Actions { get; }
        bool HasEmptyActionList();
        Task EnsureSessionCreated(Guid? byPassContextId=null);
    }
    public class TestSession : ISessionService
    {
        public List<SessionService.ActionRecord> Actions { get; }=[];
        public bool HasEmptyActionList()=>Actions.Count==0;
        public Task EnsureSessionCreated(Guid? byPassContextId=null)=>Task.CompletedTask;
    }
}
