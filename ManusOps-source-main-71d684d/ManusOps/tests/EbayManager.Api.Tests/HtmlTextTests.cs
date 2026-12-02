using EbayManager.Api.Common.Text;

namespace EbayManager.Api.Tests;

public class HtmlTextTests
{
    [Fact]
    public void Strips_ebay_email_html_to_readable_text()
    {
        var html = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><style>body{margin:0}@font-face{font-family:\"Market Sans\";src:url(https://ir.ebaystatic.com/x.woff2)}</style></head>" +
                   "<body><!--comment--><div><h1>Your order is confirmed</h1><p>Hi&nbsp;buyer,</p><p>Thanks for your purchase &amp; support.</p>" +
                   "<table><tr><td>Total: $249.99</td></tr></table><script>track()</script></div></body></html>";
        var text = HtmlText.ToPlainText(html);

        Assert.DoesNotContain("<", text);
        Assert.DoesNotContain("font-family", text);
        Assert.DoesNotContain("track()", text);
        Assert.Contains("Your order is confirmed", text);
        Assert.Contains("Hi buyer,", text);
        Assert.Contains("Thanks for your purchase & support.", text);
        Assert.Contains("Total: $249.99", text);
    }

    [Fact]
    public void Plain_text_returned_unchanged()
    {
        Assert.Equal("Hello, is this in stock?", HtmlText.ToPlainText("  Hello, is this in stock?  "));
        Assert.Equal(string.Empty, HtmlText.ToPlainText(null));
    }
}
