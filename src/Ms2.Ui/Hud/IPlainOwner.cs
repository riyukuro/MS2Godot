namespace Ms2.Ui.Hud;

/// <summary>What a plain window needs of its controller. A <see cref="PlainController{TModel}"/> has it all; a modal dialog's controller has a base of its own and brings it itself.</summary>
public interface IPlainOwner<TModel> where TModel : PlainModel
{
    string Movie { get; }
    TModel Native { get; set; }
    bool SlotMembers(string binding, List<(string Name, object Value)> members);
    IDictionary<string, object> GetSlotTooltip(string slot);
    IDictionary<string, object> GetTooltip(object[] args);
}
