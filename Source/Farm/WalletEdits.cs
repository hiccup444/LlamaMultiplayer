using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Guests send how much they spent or earned, so two people can use the farm's money at the same time.
    static class WalletEdits
    {
        const double most=1e10;

        static double Balance(JObject wallet) => (double)wallet["initialValue"];

        internal static string Changes(int row,string before,string after)
        {
            double amount=Balance(JObject.Parse(after))-Balance(JObject.Parse(before));
            return amount==0?null:Native.Compact(new JObject{["amount"]=amount});
        }

        internal static string Apply(int row,string snapshot,string edits)
        {
            var wallet=JObject.Parse(snapshot);
            double balance=Balance(wallet)+(double)JObject.Parse(edits)["amount"];
            if(!(balance>=0) || balance>most)return null;
            wallet["initialValue"]=(float)balance;
            return Native.Compact(wallet);
        }
    }
}
