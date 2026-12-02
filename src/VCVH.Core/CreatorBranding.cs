namespace VCVH.Core;

public static class CreatorBranding
{
    public const string DefaultThanks="Thank you for downloading and supporting my artwork!\nI hope you enjoy this collection.\n\nCreated by VCVH.";
    public static string? ValidatePixiv(string? input)
    {
        if(string.IsNullOrWhiteSpace(input))return null;
        string value=input.Trim();
        PackageRules.Require(value.Length<=256&&Uri.TryCreate(value,UriKind.Absolute,out var u)&&
            u.Scheme=="https"&&(u.Host=="www.pixiv.net"||u.Host=="pixiv.net")&&u.IsDefaultPort&&
            u.UserInfo.Length==0&&u.Query.Length==0&&u.Fragment.Length==0&&
            System.Text.RegularExpressions.Regex.IsMatch(u.AbsolutePath,@"\A/(?:[a-z]{2}/)?users/[0-9]+/?\z"),
            "Enter a valid HTTPS Pixiv user profile URL.");
        return value;
    }
    public static string FinishText(string? notes,string? profile)
    {
        string text=string.IsNullOrWhiteSpace(notes)?DefaultThanks:notes.TrimEnd();
        string? link=ValidatePixiv(profile);
        if(link!=null&&!text.Contains(link,StringComparison.Ordinal))text+="\n\nMore artwork on Pixiv:\n"+link;
        return text;
    }
    private static string PreferencePath()
    {
        string home=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(string.IsNullOrWhiteSpace(home))throw new InvalidOperationException("Local settings directory unavailable.");
        return Path.Combine(home,"VCVH","InstallerBuilder","pixiv-profile.txt");
    }
    public static string? LoadProfile()
    {
        string file=PreferencePath();
        if(!File.Exists(file))return null;
        PackageRules.Require(new FileInfo(file).Length<=1024,"Invalid local profile settings.");
        return ValidatePixiv(File.ReadAllText(file));
    }
    public static void SaveProfile(string? input)
    {
        string? value=ValidatePixiv(input);
        string file=PreferencePath();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,value??"");File.Move(temp,file,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
