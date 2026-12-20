using System.Text;

namespace Xys {
internal class Probe {
    public static string Summary(Reader r) {
        var report=new StringBuilder();
        foreach(var m in MonitorInfo.Enumerate()) report.AppendLine(m.ToString());
        report.AppendLine("Raw Input  "+r.Status+"  读取错误 "+r.Errors);
        foreach(var d in r.Devices.Values) {
            report.AppendLine((d.Pen?"笔 ":"鼠标 ")+d.Id+"  "+d.Collection+" "+d.Key.Substring(0,4)+"  包 "+d.Packets+"  有效 "+d.Data.Count);
            if(d.Pen) foreach(var c in d.Values)
                report.AppendLine("  Report "+c.Report+"  "+c.Page.ToString("X")+":"+c.First.ToString("X")+
                    "  "+c.Min+".."+c.Max+"  "+c.Bits+" bits");
        }
        return report.ToString();
    }
}
}
