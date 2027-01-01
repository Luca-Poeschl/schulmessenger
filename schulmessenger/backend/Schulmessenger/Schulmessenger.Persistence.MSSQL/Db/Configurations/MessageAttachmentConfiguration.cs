using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Schulmessenger.Domain.Entities;

namespace Schulmessenger.Persistence.MSSQL.Db.Configurations;

public class MessageAttachmentConfiguration : IEntityTypeConfiguration<MessageAttachment>
{
    public void Configure(EntityTypeBuilder<MessageAttachment> builder)
    {
        builder.ToTable("MessageAttachment");
        builder.HasKey(a => a.AttachmentId);
        builder.Property(a => a.AttachmentId).ValueGeneratedOnAdd();
        
        builder.Property(a => a.FileName)
            .IsRequired()
            .HasMaxLength(255);
        
        builder.Property(a => a.ContentType)
            .IsRequired()
            .HasMaxLength(128);
        
        builder.Property(a => a.FileSize)
            .IsRequired();
        
        builder.Property(a => a.Data)
            .IsRequired()
            .HasMaxLength(10 * 1024 * 1024);
        
        builder.HasOne(a => a.Message)
            .WithMany(m => m.MessageAttachments)
            .HasForeignKey(a => a.MessageId)
            .OnDelete(DeleteBehavior.NoAction);
        
        builder.HasOne(a => a.Chat)
            .WithMany(c => c.MessageAttachments)
            .HasForeignKey(a => a.ChatId)
            .OnDelete(DeleteBehavior.NoAction);
        
        builder.HasOne(a => a.User)
            .WithMany(u => u.MessageAttachments)
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}