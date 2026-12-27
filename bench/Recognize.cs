using System;
using System.Diagnostics;

namespace RustyGestures
{
    internal static class RecognizeBench
    {
        public static void Main()
        {
            var r=new Recognizer(new Config());
            int count=0;
            r.EnterGrid=(g,op)=>true;
            r.Finish=(g,op)=>count++;
            Action<int> repeat=n=>{
                for(int i=0;i<n;i++)
                {
                    int t=i*200;
                    r.Frame(3,40,40,t);
                    r.Frame(3,42,40,t+8);
                    r.Frame(3,44,40,t+16);
                    r.Frame(0,0,0,t+48);
                }
            };
            repeat(1000);
            var times=new double[7];
            for(int j=0;j<times.Length;j++)
            {
                var clock=Stopwatch.StartNew();
                repeat(50000);
                times[j]=clock.Elapsed.TotalMilliseconds*1000/50000;
            }
            if(count!=351000) throw new Exception("Missing gesture");
            Array.Sort(times);
            Console.WriteLine("Median CPU path (us/gesture): {0:0.000}",times[3]);
        }
    }
}
