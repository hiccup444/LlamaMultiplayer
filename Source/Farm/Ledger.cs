using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // One line of the farm's money history.
    internal sealed class Payment
    {
        public string id,who,item,kind; // who is their name
        public float amount;
        public int day,minute,count;
        internal Payment Freeze()=>(Payment)MemberwiseClone();
    }

    internal sealed partial class Farm
    {
        const int oldestPayment=60;
        public List<Payment> payments=new List<Payment>();

        internal void Paid(Payment next)
        {
            if(next.amount==0)return;
            // Selling ten carrots one by one is one line.
            var last=payments.Count==0?null:payments[payments.Count-1];
            if(last!=null && last.id==next.id && last.item==next.item && last.kind==next.kind && last.day==next.day && last.amount>0==next.amount>0)
            {
                last.amount+=next.amount;
                last.count+=next.count;
                last.minute=next.minute;
                return;
            }
            payments.Add(next);
            if(payments.Count>oldestPayment)payments.RemoveAt(0);
        }
    }

    internal sealed partial class Session
    {
        internal void Record(string who,float before,float after,string item=null,int count=0,string kind=null)
        {
            farm.Paid(new Payment{id=who,who=farm.players[who].name,amount=after-before,item=item,count=count,kind=kind,
                day=Today,minute=(int)(native.Clock.time/60)});
        }

        // What moved along with the money says what it was for.
        internal static void Reason(Dictionary<int,string> rows,string bag,out string item,out int count,out string kind)
        {
            item=kind=null;
            count=0;
            if(rows.TryGetValue(Native.bag,out var now) && bag!=null)
            {
                var edits=BagEdits.Changes(Native.bag,bag,now);
                var moved=edits==null?null:(JObject)JObject.Parse(edits)["items"];
                if(moved!=null && moved.Count==1)
                {
                    var one=moved.Properties().First();
                    item=one.Name;
                    count=System.Math.Abs((int)one.Value["count"]);
                    return;
                }
                if(moved!=null && moved.Count>1){kind="Several items";return;}
            }
            if(rows.ContainsKey(Native.buildings))kind="Buildings";
            else if(rows.ContainsKey(Native.herd) || rows.ContainsKey(Native.wildAnimals))kind="Animals";
            else if(rows.ContainsKey(Native.feed) || rows.ContainsKey(Native.water))kind="Feed and water";
            else if(rows.ContainsKey(Native.jobs) || rows.ContainsKey(Native.flags))kind="Jobs and repairs";
        }

        [FromGuest("payments")]
        void SendPayments(string who,Parcel m) => Tell(who,new Parcel{op="paymentList",data=Wire.Json(farm.payments.Skip(farm.payments.Count-30).ToList())});

        [FromHost("paymentList")]
        void ShowPayments(Parcel m) => plugin.ui.Payments(this,Wire.Read<List<Payment>>(m.data));
    }

    internal sealed partial class CoopMenu
    {
        bool wantsPayments;

        void AskPayments()
        {
            wantsPayments=true;
            Plugin.Current.AskHost(new Parcel{op="payments"});
        }

        internal void Payments(Session s,List<Payment> payments)
        {
            if(!wantsPayments || !surface)return;
            wantsPayments=false;
            Begin("Farm money   |   $"+s.hero.playerMoney.initialValue.ToString("0.##"),Manage);
            foreach(var paid in Enumerable.Reverse(payments))Option(s.Describe(paid),()=>{});
            if(payments.Count==0)Option("Nothing yet",Manage);
            Option("Back",Manage);
            Show();
        }
    }

    internal sealed partial class Session
    {
        internal string Describe(Payment paid)
        {
            string what=paid.kind??(paid.amount>0?"Earned":"Spent");
            if(paid.item!=null)
            {
                var item=native.Bag.itemDictionaryx.TryGet(paid.item);
                what=(paid.count>1?paid.count+" ":"")+(item?item.DisplayName:paid.item);
            }
            string when=paid.day==Today?$"{paid.minute/60%24:00}:{paid.minute%60:00}":paid.day==Today-1?"yesterday":(Today-paid.day)+" days ago";
            return paid.who+": "+what+"\n"+(paid.amount<0?"-$":"+$")+System.Math.Abs(paid.amount).ToString("0.##")+", "+when;
        }
    }
}
