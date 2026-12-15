using Cutlify.Download;
using Xunit;

namespace Cutlify.Tests
{
    public class DownloaderTests
    {
        [Fact]
        public void Parse_GroupsByHeight_AddsBestAudioToVideoOnly()
        {
            const string json = @"{""title"":""Demo"",""uploader"":""Yo"",""duration"":422,""view_count"":94097,""upload_date"":""20261116"",
              ""thumbnail"":""https://i.ytimg.com/vi/x/maxresdefault.webp"",
              ""subtitles"":{""es"":[],""live_chat"":[]},
              ""formats"":[
                {""vcodec"":""none"",""acodec"":""opus"",""abr"":130,""filesize"":1000},
                {""vcodec"":""none"",""acodec"":""mp4a"",""abr"":64,""filesize"":500},
                {""vcodec"":""avc1"",""acodec"":""none"",""height"":1080,""width"":1920,""fps"":60,""filesize"":9000},
                {""vcodec"":""vp9"",""acodec"":""none"",""height"":1080,""width"":1920,""fps"":60,""filesize"":7000},
                {""vcodec"":""avc1"",""acodec"":""mp4a"",""height"":360,""width"":640,""fps"":30,""filesize_approx"":2000}
              ]}";
            var i = Downloader.Parse(json, "https://www.youtube.com/watch?v=x");
            Assert.Equal("YouTube", i.Platform);
            Assert.Equal(2, i.Qualities.Count);
            Assert.Equal(1080, i.Qualities[0].Height);
            Assert.Equal(10000, i.Qualities[0].Size); // 9000 de vídeo + 1000 del mejor audio
            Assert.Equal(2000, i.Qualities[1].Size);  // ya trae audio
            Assert.Equal(130, i.AudioBitrate);
            Assert.Equal(new[] { "es" }, i.Subtitles);
            Assert.Equal(94097, i.Views);
        }

        [Theory]
        [InlineData("https://youtu.be/abc", true)]
        [InlineData("hola mundo", false)]
        [InlineData("ftp://x.com/a", false)]
        public void LooksLikeUrl(string s, bool ok) => Assert.Equal(ok, Downloader.LooksLikeUrl(s));
    }
}
